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
        var json = await _db.Boards.AsNoTracking()
            .Select(b => b.BoardJson)
            .SingleOrDefaultAsync(ct);

        return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<BoardData>(json);
    }

    public async Task<bool> UpdateAsync(BoardData boardData, CancellationToken ct = default) =>
        await WriteAsync(_ => boardData, ct) != null;

    public async Task<bool> UpdateFromAiAsync(BoardData boardData, CancellationToken ct = default) =>
        await WriteAsync(board =>
        {
            board.PreviousBoardJson = board.BoardJson;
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
