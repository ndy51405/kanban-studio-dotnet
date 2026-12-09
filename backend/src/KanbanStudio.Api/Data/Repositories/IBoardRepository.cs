using KanbanStudio.Api.Models;

namespace KanbanStudio.Api.Data.Repositories;

public interface IBoardRepository
{
    Task<BoardData?> GetByUsernameAsync(string username, CancellationToken ct = default);

    /// <summary>Replaces the user's board. Returns false if the user or board does not exist.</summary>
    Task<bool> UpdateAsync(string username, BoardData boardData, CancellationToken ct = default);
}
