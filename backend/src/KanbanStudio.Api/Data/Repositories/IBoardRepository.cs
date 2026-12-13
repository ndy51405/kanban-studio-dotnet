using KanbanStudio.Api.Models;

namespace KanbanStudio.Api.Data.Repositories;

/// <summary>The current tenant's board. Every method is scoped by KanbanDbContext's tenant filter.</summary>
public interface IBoardRepository
{
    Task<BoardData?> GetAsync(CancellationToken ct = default);

    /// <summary>Replaces the board. Returns false if the tenant has no board.</summary>
    Task<bool> UpdateAsync(BoardData boardData, CancellationToken ct = default);

    /// <summary>Replaces the board with the sample data. Returns the new board, or null if the tenant has none.</summary>
    Task<BoardData?> ResetAsync(CancellationToken ct = default);
}
