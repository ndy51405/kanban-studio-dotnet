using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KanbanStudio.Api.Data.Configurations;

public class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> e)
    {
        e.ToTable("tenants");
        e.HasKey(t => t.Id);
        e.Property(t => t.Id).HasColumnName("id");
        e.Property(t => t.Name).HasColumnName("name").IsRequired();
        e.Property(t => t.CreatedAt).HasColumnName("created_at");
    }
}
