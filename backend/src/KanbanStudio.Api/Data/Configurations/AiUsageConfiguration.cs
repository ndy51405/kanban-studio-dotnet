using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KanbanStudio.Api.Data.Configurations;

public class AiUsageConfiguration : IEntityTypeConfiguration<AiUsage>
{
    public void Configure(EntityTypeBuilder<AiUsage> e)
    {
        e.ToTable("ai_usage");
        e.HasKey(u => u.Id);
        e.Property(u => u.Id).HasColumnName("id");
        e.Property(u => u.TenantId).HasColumnName("tenant_id");
        e.Property(u => u.UsageDate).HasColumnName("usage_date");
        e.Property(u => u.Count).HasColumnName("count");

        // AiUsageService increments with INSERT ... ON CONFLICT (tenant_id, usage_date), which needs this index.
        e.HasIndex(u => new { u.TenantId, u.UsageDate }).IsUnique();
        // The site-wide daily total sums every tenant's row for one date.
        e.HasIndex(u => u.UsageDate);

        e.HasOne(u => u.Tenant)
            .WithMany()
            .HasForeignKey(u => u.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
