using System.Text.Json;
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
            board.PreviousBoardJson = JsonSerializer.Serialize(ReadTables(board));
            return boardData;
        }, ct) != null;

    public Task<BoardData?> UndoAiChangeAsync(CancellationToken ct = default) =>
        WriteAsync(board =>
        {
            if (board.PreviousBoardJson is not { Length: > 0 } previous) return null;

            board.PreviousBoardJson = null;
            return JsonSerializer.Deserialize<BoardData>(previous);
        }, ct);

    public Task<BoardData?> ResetAsync(string? locale, CancellationToken ct = default) =>
        WriteAsync(board =>
        {
            // A reset is a fresh start: there is no AI change left to undo.
            board.PreviousBoardJson = null;
            return BoardSeed.Create(locale);
        }, ct);

    /// <summary>
    /// The board as its Columns and Cards have it. Not BoardJson: after going back from release R3, which no longer
    /// writes it, that is out of date.
    /// </summary>
    private static BoardData ReadTables(Board board)
    {
        var cards = board.Cards.OrderBy(c => c.Position, StringComparer.Ordinal).ToList();
        return new BoardData
        {
            Columns = board.Columns.OrderBy(c => c.Position, StringComparer.Ordinal).Select(c => new Column
            {
                Id = c.PublicId,
                Title = c.Title,
                CardIds = cards.Where(card => card.ColumnId == c.Id).Select(card => card.PublicId).ToList(),
            }).ToList(),
            Cards = cards.ToDictionary(c => c.PublicId, c => new Models.Card { Id = c.PublicId, Title = c.Title, Details = c.Details }),
        };
    }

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
        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return data;
    }
}
