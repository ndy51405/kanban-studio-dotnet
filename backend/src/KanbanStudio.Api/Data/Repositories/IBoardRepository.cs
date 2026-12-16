using KanbanStudio.Api.Models;

namespace KanbanStudio.Api.Data.Repositories;

/// <summary>The current tenant's board. Every method is scoped by KanbanDbContext's tenant filter.</summary>
public interface IBoardRepository
{
    Task<BoardData?> GetAsync(CancellationToken ct = default);

    /// <summary>Replaces the board. Returns false if the tenant has no board.</summary>
    Task<bool> UpdateAsync(BoardData boardData, CancellationToken ct = default);

    /// <summary>
    /// Replaces the board with an AI-made one and keeps the current board so <see cref="UndoAiChangeAsync"/> can
    /// bring it back. Returns false if the tenant has no board.
    /// </summary>
    Task<bool> UpdateFromAiAsync(BoardData boardData, CancellationToken ct = default);

    /// <summary>
    /// Restores the board kept by the last <see cref="UpdateFromAiAsync"/> and forgets it.
    /// Returns the restored board, or null when there is nothing to undo.
    /// </summary>
    Task<BoardData?> UndoAiChangeAsync(CancellationToken ct = default);

    /// <summary>
    /// Replaces the board with the sample data in <paramref name="locale"/>. Returns the new board, or null if the
    /// tenant has none.
    /// </summary>
    Task<BoardData?> ResetAsync(string? locale, CancellationToken ct = default);
}
