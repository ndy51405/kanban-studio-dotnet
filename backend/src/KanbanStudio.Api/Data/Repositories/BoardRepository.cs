using KanbanStudio.Api.Data.Entities;
using KanbanStudio.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace KanbanStudio.Api.Data.Repositories;

public class BoardRepository : IBoardRepository
{
    private readonly KanbanDbContext _db;

    public BoardRepository(KanbanDbContext db)
    {
        _db = db;
    }

    public async Task<BoardData?> GetAsync(CancellationToken ct = default)
    {
        // One SQL statement, not a split query: the columns and cards must come from the same moment, or a write in
        // between could leave a card missing or in two columns.
        var columns = await _db.Boards.AsNoTracking()
            .Select(b => b.Columns.OrderBy(c => c.Position).Select(c => new
            {
                c.PublicId,
                c.Title,
                Cards = b.Cards.Where(card => card.ColumnId == c.Id).OrderBy(card => card.Position)
                    .Select(card => new Models.Card { Id = card.PublicId, Title = card.Title, Details = card.Details })
                    .ToList(),
            }).ToList())
            .AsSingleQuery()
            .SingleOrDefaultAsync(ct);
        if (columns == null) return null;

        return new BoardData
        {
            Columns = columns
                .Select(c => new Column { Id = c.PublicId, Title = c.Title, CardIds = c.Cards.Select(card => card.Id).ToList() })
                .ToList(),
            Cards = columns.SelectMany(c => c.Cards).ToDictionary(card => card.Id),
        };
    }

    public async Task<bool> UpdateAsync(BoardData boardData, CancellationToken ct = default) =>
        await WriteAsync(_ => boardData, ct) != null;

    public async Task<bool> UpdateFromAiAsync(BoardData boardData, CancellationToken ct = default) =>
        await WriteAsync(board =>
        {
            board.PreviousBoardJson = BoardSnapshot.Take(board);
            return boardData;
        }, ct) != null;

    public async Task<BoardData?> UndoAiChangeAsync(CancellationToken ct = default)
    {
        var restored = await WriteAsync(board =>
        {
            if (board.PreviousBoardJson is not { Length: > 0 } previous) return null;

            board.PreviousBoardJson = null;
            return BoardSnapshot.Read(previous);
        }, ct);
        // The snapshot's extra values stay out of the response.
        return restored == null ? null : new BoardData { Columns = restored.Columns, Cards = restored.Cards };
    }

    public Task<BoardData?> ResetAsync(string? locale, CancellationToken ct = default) =>
        WriteAsync(board =>
        {
            // A reset is a fresh start: there is no AI change left to undo.
            board.PreviousBoardJson = null;
            return BoardSeed.Create(locale);
        }, ct);

    /// <summary>
    /// Replaces the board with what <paramref name="change"/> returns, in one transaction. Returns the new board, or
    /// null, with nothing written, when the tenant has no board or <paramref name="change"/> returns null.
    /// </summary>
    private async Task<BoardData?> WriteAsync(Func<Board, BoardData?> change, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);

        // Updating the row first locks it, so writes to one board run one after the other and each compares against
        // the rows the previous one left.
        var locked = await _db.Boards.ExecuteUpdateAsync(s => s.SetProperty(b => b.UpdatedAt, now), ct);
        if (locked == 0) return null;

        var board = await _db.Boards.Include(b => b.Columns).Include(b => b.Cards).AsSplitQuery().SingleAsync(ct);
        if (change(board) is not { } data) return null;

        BoardWriter.Write(_db, board, data, now);
        if (data is BoardSnapshot snapshot)
        {
            await RestoreExtrasAsync(board, snapshot, ct);
        }
        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return data;
    }

    /// <summary>
    /// Gives the cards and columns that <paramref name="snapshot"/> brought back their other values. Those that were
    /// never deleted still have theirs.
    /// </summary>
    private async Task RestoreExtrasAsync(Board board, BoardSnapshot snapshot, CancellationToken ct)
    {
        foreach (var column in board.Columns.Where(c => _db.Entry(c).State == EntityState.Added))
        {
            column.WipLimit = snapshot.WipLimits.TryGetValue(column.PublicId, out var limit) ? limit : null;
        }
        foreach (var card in board.Cards.Where(c => _db.Entry(c).State == EntityState.Added))
        {
            if (!snapshot.CardExtras.TryGetValue(card.PublicId, out var extras)) continue;

            card.Priority = extras.Priority;
            card.DueDate = extras.DueDate;
            // The assignee may have been deleted since.
            card.AssigneeId = await _db.Users.AnyAsync(u => u.Id == extras.AssigneeId, ct) ? extras.AssigneeId : null;
        }
    }
}
