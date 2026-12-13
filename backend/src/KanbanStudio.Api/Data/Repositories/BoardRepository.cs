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

    public async Task<BoardData?> ResetAsync(CancellationToken ct = default)
    {
        var sample = BoardSeed.Create();
        return await UpdateAsync(sample, ct) ? sample : null;
    }
}
