namespace KanbanStudio.Api.Data.Entities;

/// <summary>How many AI chat requests a tenant made on one UTC day; one row per tenant per day.</summary>
public class AiUsage : ITenantOwned
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public DateOnly UsageDate { get; set; }
    public int Count { get; set; }

    public Tenant Tenant { get; set; } = null!;
}
