namespace KanbanStudio.Api.Data.Entities;

/// <summary>A tenant's kanban board, stored as one JSON document (one board per tenant).</summary>
public class Board : ITenantOwned
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public string BoardJson { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; }

    public Tenant Tenant { get; set; } = null!;
}
