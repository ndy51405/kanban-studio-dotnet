using System.Text.Json;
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

    public async Task<bool> UpdateAsync(BoardData boardData, CancellationToken ct = default)
    {
        var board = await _db.Boards.SingleOrDefaultAsync(ct);
        if (board == null) return false;

        board.BoardJson = JsonSerializer.Serialize(boardData);
        board.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> UpdateFromAiAsync(BoardData boardData, CancellationToken ct = default)
    {
        var board = await _db.Boards.SingleOrDefaultAsync(ct);
        if (board == null) return false;

        board.PreviousBoardJson = board.BoardJson;
        board.BoardJson = JsonSerializer.Serialize(boardData);
        board.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<BoardData?> UndoAiChangeAsync(CancellationToken ct = default)
    {
        var board = await _db.Boards.SingleOrDefaultAsync(ct);
        if (board?.PreviousBoardJson is not { Length: > 0 } previous) return null;

        board.BoardJson = previous;
        board.PreviousBoardJson = null;
        board.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        return JsonSerializer.Deserialize<BoardData>(previous);
    }

    public async Task<BoardData?> ResetAsync(string? locale, CancellationToken ct = default)
    {
        var board = await _db.Boards.SingleOrDefaultAsync(ct);
        if (board == null) return null;

        // A reset is a fresh start: there is no AI change left to undo.
        var sample = BoardSeed.Create(locale);
        board.BoardJson = JsonSerializer.Serialize(sample);
        board.PreviousBoardJson = null;
        board.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        return sample;
    }
}
