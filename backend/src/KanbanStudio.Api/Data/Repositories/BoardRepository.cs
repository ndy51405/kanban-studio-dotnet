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

    public async Task<BoardData?> GetByUsernameAsync(string username, CancellationToken ct = default)
    {
        var json = await _db.Boards.AsNoTracking()
            .Where(b => b.User.Username == username)
            .Select(b => b.BoardJson)
            .SingleOrDefaultAsync(ct);

        return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<BoardData>(json);
    }

    public async Task<bool> UpdateAsync(string username, BoardData boardData, CancellationToken ct = default)
    {
        var board = await _db.Boards.SingleOrDefaultAsync(b => b.User.Username == username, ct);
        if (board == null) return false;

        board.BoardJson = JsonSerializer.Serialize(boardData);
        board.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }
}
