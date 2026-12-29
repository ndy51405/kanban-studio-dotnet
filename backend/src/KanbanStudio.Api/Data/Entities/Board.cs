namespace KanbanStudio.Api.Data.Entities;

/// <summary>
/// A tenant's kanban board (one board per tenant). Its content is stored twice while it moves out of
/// <see cref="BoardJson"/> and into <see cref="Columns"/> and <see cref="Cards"/>; change it only through
/// <see cref="BoardWriter"/>.
/// </summary>
public class Board : ITenantOwned
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public string Name { get; set; } = "Kanban Studio";

    /// <summary>The whole board as one JSON document. No longer read, except to take the snapshot for undoing an AI change.</summary>
    public string BoardJson { get; set; } = string.Empty;

    /// <summary>The board as it was before the last AI change, so the user can undo it; null when there is nothing to undo.</summary>
    public string? PreviousBoardJson { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Tenant Tenant { get; set; } = null!;
    public List<BoardColumn> Columns { get; set; } = [];
    public List<Card> Cards { get; set; } = [];
}
