using KanbanStudio.Api.Data.Entities;
using KanbanStudio.Api.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace KanbanStudio.Api.Data;

public class KanbanDbContext : DbContext
{
    private readonly ITenantContext? _tenant;

    public KanbanDbContext(DbContextOptions<KanbanDbContext> options, ITenantContext? tenant = null) : base(options)
    {
        _tenant = tenant;
    }

    /// <summary>
    /// The tenant every query is filtered to. With no tenant (null) tenant-owned queries return nothing;
    /// code that must look across tenants, such as sign-in, calls <c>IgnoreQueryFilters()</c> explicitly.
    /// </summary>
    public long? CurrentTenantId => _tenant?.TenantId;

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Board> Boards => Set<Board>();
    public DbSet<BoardColumn> BoardColumns => Set<BoardColumn>();
    public DbSet<Card> Cards => Set<Card>();
    public DbSet<ChatSession> ChatSessions => Set<ChatSession>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<AiUsage> AiUsage => Set<AiUsage>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // The composite foreign keys repeat tenant_id only as a guard, so an index per foreign key would mostly
        // duplicate existing ones. Each configuration declares the indexes it needs.
        configurationBuilder.Conventions.Remove(typeof(ForeignKeyIndexConvention));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Picks up every IEntityTypeConfiguration<T> in Data/Configurations.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(KanbanDbContext).Assembly);

        // EF Core re-reads CurrentTenantId for every query, so one model serves all tenants.
        modelBuilder.Entity<User>().HasQueryFilter(u => u.TenantId == CurrentTenantId);
        modelBuilder.Entity<Board>().HasQueryFilter(b => b.TenantId == CurrentTenantId);
        modelBuilder.Entity<BoardColumn>().HasQueryFilter(c => c.TenantId == CurrentTenantId);
        modelBuilder.Entity<Card>().HasQueryFilter(c => c.TenantId == CurrentTenantId);
        modelBuilder.Entity<ChatSession>().HasQueryFilter(s => s.TenantId == CurrentTenantId);
        modelBuilder.Entity<ChatMessage>().HasQueryFilter(m => m.TenantId == CurrentTenantId);
        modelBuilder.Entity<AiUsage>().HasQueryFilter(u => u.TenantId == CurrentTenantId);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampAndGuardTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampAndGuardTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <summary>
    /// Within a tenant, new tenant-owned rows get the current tenant, and writing another tenant's row throws.
    /// </summary>
    private void StampAndGuardTenant()
    {
        if (CurrentTenantId is not { } tenantId)
        {
            return;
        }

        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            // Rows of a tenant created in this same save (registration) belong to that new tenant, whose id is still
            // temporary. This also covers rows that reach the tenant only through their board.
            if (entry.State is EntityState.Added && entry.Property(e => e.TenantId).IsTemporary)
            {
                continue;
            }

            if (entry.State is EntityState.Added && entry.Entity.TenantId == 0)
            {
                entry.Entity.TenantId = tenantId;
            }
            else if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                     && entry.Entity.TenantId != tenantId)
            {
                throw new InvalidOperationException("Cannot write data that belongs to another tenant.");
            }
        }
    }
}
