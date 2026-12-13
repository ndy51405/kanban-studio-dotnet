namespace KanbanStudio.Api.Data.Entities;

/// <summary>Marks rows that belong to a tenant; KanbanDbContext filters them to the current tenant.</summary>
public interface ITenantOwned
{
    long TenantId { get; set; }
}
