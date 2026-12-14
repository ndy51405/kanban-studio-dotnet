namespace KanbanStudio.Api.Data.Entities;

/// <summary>A tenant's kanban board, stored as one JSON document (one board per tenant).</summary>
public class Board : ITenantOwned
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public string BoardJson { get; set; } = string.Empty;

    /// <summary>The board as it was before the last AI change, so the user can undo it; null when there is nothing to undo.</summary>
    public string? PreviousBoardJson { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Tenant Tenant { get; set; } = null!;
}
