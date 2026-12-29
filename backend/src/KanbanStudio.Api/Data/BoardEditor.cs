using KanbanStudio.Api.Data.Entities;
using KanbanStudio.Api.Limits;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using CardRow = KanbanStudio.Api.Data.Entities.Card;

namespace KanbanStudio.Api.Data;

public enum EditOutcome { Done, NotFound, Invalid, Conflict }

/// <summary>
/// The result of a change. <c>Value</c> is the new state when it is Done, and the current state when it is a Conflict;
/// <c>Detail</c> explains any other outcome than Done.
/// </summary>
public record EditResult<T>(EditOutcome Outcome, T? Value = null, string? Detail = null) where T : class;

/// <summary>
/// Reads boards with their versions and changes one card or column at a time. A change names the version it is based on
/// and is refused when the row has changed since. Scoped to the current tenant by KanbanDbContext's filter.
/// </summary>
public class BoardEditor
{
    private readonly KanbanDbContext _db;
    private readonly BoardLimitsOptions _limits;

    public BoardEditor(KanbanDbContext db, IOptions<BoardLimitsOptions> limits)
    {
        _db = db;
        _limits = limits.Value;
    }

    public Task<List<BoardSummary>> ListAsync(CancellationToken ct) =>
        _db.Boards.OrderBy(b => b.Id).Select(b => new BoardSummary(b.Id, b.Name)).ToListAsync(ct);

    public async Task<BoardView?> GetAsync(long boardId, CancellationToken ct)
    {
        // One SQL statement, for the same reason as BoardRepository.GetAsync.
        var board = await _db.Boards.AsNoTracking()
            .Where(b => b.Id == boardId)
            .Select(b => new
            {
                b.Name,
                Columns = b.Columns.OrderBy(c => c.Position).Select(c => new
                {
                    c.PublicId,
                    c.Title,
                    c.WipLimit,
                    c.Version,
                    Cards = b.Cards.Where(card => card.ColumnId == c.Id).OrderBy(card => card.Position)
                        .Select(card => new CardView(card.PublicId, c.PublicId, card.Title, card.Details,
                            card.Priority, card.AssigneeId, card.DueDate, card.Version))
                        .ToList(),
                }).ToList(),
            })
            .AsSingleQuery()
            .SingleOrDefaultAsync(ct);

        return board == null ? null : new BoardView(boardId, board.Name,
            board.Columns.Select(c => new ColumnWithCards(c.PublicId, c.Title, c.WipLimit, c.Version, c.Cards.Select(card => card.Id).ToList())).ToList(),
            board.Columns.SelectMany(c => c.Cards).ToDictionary(card => card.Id));
    }

    public Task<EditResult<CardView>> CreateCardAsync(long boardId, CreateCardRequest request, CancellationToken ct) =>
        WriteAsync<CardView>(boardId, async now =>
        {
            var id = request.Id ?? NewId("card");
            var problem = BoardValidator.CheckId(id, "card", _limits) ?? CheckTitle(request.Title) ?? CheckDetails(request.Details)
                ?? CheckPriority(request.Priority) ?? await CheckAssigneeAsync(request.AssigneeId, ct);
            if (problem != null) return Invalid<CardView>(problem);

            var column = await FindColumnAsync(boardId, request.ColumnId, ct);
            if (column == null) return ColumnNotFound<CardView>();
            if (await FindCardAsync(boardId, id, ct) is { } existing)
            {
                return new(EditOutcome.Conflict, ToView(existing), "A card with this id already exists.");
            }
            if (await _db.Cards.CountAsync(c => c.BoardId == boardId, ct) >= _limits.MaxCards)
            {
                return Invalid<CardView>($"The board already has {_limits.MaxCards} cards, the most it can hold.");
            }

            var card = new CardRow
            {
                BoardId = boardId,
                TenantId = column.TenantId,
                Column = column,
                PublicId = id,
                Title = request.Title!,
                Details = request.Details ?? string.Empty,
                Priority = request.Priority,
                AssigneeId = request.AssigneeId,
                DueDate = request.DueDate,
                CreatedAt = now,
                UpdatedAt = now,
            };
            await PlaceAsync(card, column, null, null, now, ct);
            _db.Cards.Add(card);
            await _db.SaveChangesAsync(ct);
            return new(EditOutcome.Done, ToView(card));
        }, ct);

    public Task<EditResult<CardView>> UpdateCardAsync(long boardId, string cardId, uint version, UpdateCardRequest request, CancellationToken ct) =>
        ChangeCardAsync(boardId, cardId, version, async (card, now) =>
        {
            var problem = (request.HasTitle ? CheckTitle(request.Title) : null)
                ?? (request.HasDetails ? CheckDetails(request.Details) : null)
                ?? (request.HasPriority ? CheckPriority(request.Priority) : null)
                ?? (request.HasAssigneeId ? await CheckAssigneeAsync(request.AssigneeId, ct) : null);
            if (problem != null) return Invalid<CardView>(problem);

            if (request.HasTitle) card.Title = request.Title!;
            if (request.HasDetails) card.Details = request.Details ?? string.Empty;
            if (request.HasPriority) card.Priority = request.Priority;
            if (request.HasAssigneeId) card.AssigneeId = request.AssigneeId;
            if (request.HasDueDate) card.DueDate = request.DueDate;
            card.UpdatedAt = now;
            return null;
        }, ct);

    public Task<EditResult<CardView>> MoveCardAsync(long boardId, string cardId, uint version, MoveCardRequest request, CancellationToken ct) =>
        ChangeCardAsync(boardId, cardId, version, async (card, now) =>
        {
            var column = await FindColumnAsync(boardId, request.ColumnId, ct);
            if (column == null) return ColumnNotFound<CardView>();

            await PlaceAsync(card, column, request.BeforeId, request.AfterId, now, ct);
            card.Column = column;
            card.UpdatedAt = now;
            return null;
        }, ct);

    /// <summary>Deletes the card; the result's value is the card as it was.</summary>
    public Task<EditResult<CardView>> DeleteCardAsync(long boardId, string cardId, uint version, CancellationToken ct) =>
        ChangeCardAsync(boardId, cardId, version, (card, _) =>
        {
            _db.Cards.Remove(card);
            return Task.FromResult<EditResult<CardView>?>(null);
        }, ct);

    public Task<EditResult<ColumnView>> CreateColumnAsync(long boardId, CreateColumnRequest request, CancellationToken ct) =>
        WriteAsync<ColumnView>(boardId, async now =>
        {
            var id = request.Id ?? NewId("col");
            var problem = BoardValidator.CheckId(id, "column", _limits) ?? CheckColumnTitle(request.Title) ?? CheckWipLimit(request.WipLimit);
            if (problem != null) return Invalid<ColumnView>(problem);

            var columns = await _db.BoardColumns.Where(c => c.BoardId == boardId).OrderBy(c => c.Position).ToListAsync(ct);
            if (columns.Find(c => c.PublicId == id) is { } existing)
            {
                return new(EditOutcome.Conflict, ToView(existing), "A column with this id already exists.");
            }
            if (columns.Count >= _limits.MaxColumns)
            {
                return Invalid<ColumnView>($"The board already has {_limits.MaxColumns} columns, the most it can hold.");
            }

            var column = new BoardColumn
            {
                BoardId = boardId,
                PublicId = id,
                Title = request.Title!,
                WipLimit = request.WipLimit,
                Position = OrderKey.Between(columns.LastOrDefault()?.Position, null),
                CreatedAt = now,
                UpdatedAt = now,
            };
            column.TenantId = await _db.Boards.Where(b => b.Id == boardId).Select(b => b.TenantId).SingleAsync(ct);
            _db.BoardColumns.Add(column);
            await _db.SaveChangesAsync(ct);
            return new(EditOutcome.Done, ToView(column));
        }, ct);

    public Task<EditResult<ColumnView>> UpdateColumnAsync(long boardId, string columnId, uint version, UpdateColumnRequest request, CancellationToken ct) =>
        WriteAsync<ColumnView>(boardId, async now =>
        {
            var problem = (request.HasTitle ? CheckColumnTitle(request.Title) : null)
                ?? (request.HasWipLimit ? CheckWipLimit(request.WipLimit) : null);
            if (problem != null) return Invalid<ColumnView>(problem);

            var column = await FindColumnAsync(boardId, columnId, ct);
            if (column == null) return ColumnNotFound<ColumnView>();
            if (column.Version != version)
            {
                return new(EditOutcome.Conflict, ToView(column), "The column was changed since you loaded it.");
            }

            if (request.HasTitle) column.Title = request.Title!;
            if (request.HasWipLimit) column.WipLimit = request.WipLimit;
            column.UpdatedAt = now;
            await _db.SaveChangesAsync(ct);
            return new(EditOutcome.Done, ToView(column));
        }, ct);

    /// <summary>
    /// Runs <paramref name="write"/> in a transaction that holds the board's row lock, and commits it only when the
    /// outcome is Done. The lock makes writes to one board run one after the other, so sort keys and the size limits
    /// cannot be broken by requests at the same time, and a version that matches cannot go stale before the save.
    /// </summary>
    private async Task<EditResult<T>> WriteAsync<T>(long boardId, Func<DateTimeOffset, Task<EditResult<T>>> write, CancellationToken ct) where T : class
    {
        var now = DateTimeOffset.UtcNow;
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        var locked = await _db.Boards.Where(b => b.Id == boardId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.UpdatedAt, now), ct);
        if (locked == 0) return new(EditOutcome.NotFound, Detail: "Board not found");

        var result = await write(now);
        if (result.Outcome == EditOutcome.Done)
        {
            await transaction.CommitAsync(ct);
        }
        return result;
    }

    /// <summary>
    /// Changes an existing card, unless it is no longer at <paramref name="version"/>. <paramref name="change"/>
    /// returns null when it went well, or the result that explains why not.
    /// </summary>
    private Task<EditResult<CardView>> ChangeCardAsync(
        long boardId, string cardId, uint version,
        Func<CardRow, DateTimeOffset, Task<EditResult<CardView>?>> change, CancellationToken ct) =>
        WriteAsync(boardId, async now =>
        {
            var card = await FindCardAsync(boardId, cardId, ct);
            if (card == null) return new(EditOutcome.NotFound, Detail: "Card not found");
            if (card.Version != version)
            {
                return new(EditOutcome.Conflict, ToView(card), "The card was changed since you loaded it.");
            }

            if (await change(card, now) is { } failure) return failure;

            await _db.SaveChangesAsync(ct);
            return new(EditOutcome.Done, ToView(card));
        }, ct);

    /// <summary>Gives the card its sort key in <paramref name="column"/>; see <see cref="MoveCardRequest"/> for the rules.</summary>
    private async Task PlaceAsync(CardRow card, BoardColumn column, string? beforeId, string? afterId, DateTimeOffset now, CancellationToken ct)
    {
        var others = await _db.Cards.Where(c => c.ColumnId == column.Id && c.PublicId != card.PublicId)
            .OrderBy(c => c.Position).ToListAsync(ct);

        var index = others.FindIndex(c => c.PublicId == beforeId) + 1;
        if (index == 0)
        {
            index = others.FindIndex(c => c.PublicId == afterId);
            if (index < 0) index = others.Count;
        }

        var key = OrderKey.Between(
            index > 0 ? others[index - 1].Position : null,
            index < others.Count ? others[index].Position : null);
        if (key.Length <= OrderKey.MaxLength)
        {
            card.Position = key;
            return;
        }

        // Hundreds of inserts in one spot used up the key length: spread the whole column out again.
        others.Insert(index, card);
        for (var i = 0; i < others.Count; i++)
        {
            if (others[i].Position == OrderKey.At(i)) continue;
            others[i].Position = OrderKey.At(i);
            others[i].UpdatedAt = now;
        }
    }

    private Task<CardRow?> FindCardAsync(long boardId, string id, CancellationToken ct) =>
        _db.Cards.Include(c => c.Column).SingleOrDefaultAsync(c => c.BoardId == boardId && c.PublicId == id, ct);

    private Task<BoardColumn?> FindColumnAsync(long boardId, string? id, CancellationToken ct) =>
        _db.BoardColumns.SingleOrDefaultAsync(c => c.BoardId == boardId && c.PublicId == id, ct);

    private string? CheckTitle(string? title) =>
        BoardValidator.CheckText(title, "The card title", _limits.CardTitleMaxChars, required: true);

    private string? CheckDetails(string? details) =>
        BoardValidator.CheckText(details, "The card details", _limits.CardDetailsMaxChars, required: false);

    private string? CheckColumnTitle(string? title) =>
        BoardValidator.CheckText(title, "The column title", _limits.ColumnTitleMaxChars, required: true);

    private static string? CheckPriority(short? priority) =>
        priority is null or (>= 1 and <= 4) ? null : "The priority must be from 1 to 4.";

    private static string? CheckWipLimit(int? wipLimit) =>
        wipLimit is null or > 0 ? null : "The WIP limit must be more than 0.";

    private async Task<string?> CheckAssigneeAsync(long? assigneeId, CancellationToken ct) =>
        assigneeId == null || await _db.Users.AnyAsync(u => u.Id == assigneeId, ct) ? null : "The assignee does not exist.";

    private static string NewId(string prefix) => $"{prefix}-{Guid.NewGuid():N}";

    private static EditResult<T> Invalid<T>(string detail) where T : class => new(EditOutcome.Invalid, Detail: detail);

    private static EditResult<T> ColumnNotFound<T>() where T : class => new(EditOutcome.NotFound, Detail: "Column not found");

    private static CardView ToView(CardRow c) =>
        new(c.PublicId, c.Column.PublicId, c.Title, c.Details, c.Priority, c.AssigneeId, c.DueDate, c.Version);

    private static ColumnView ToView(BoardColumn c) => new(c.PublicId, c.Title, c.WipLimit, c.Version);
}
