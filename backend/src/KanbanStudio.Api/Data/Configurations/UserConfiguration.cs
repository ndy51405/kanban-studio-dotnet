using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KanbanStudio.Api.Data.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> e)
    {
        e.ToTable("users");
        e.HasKey(u => u.Id);
        e.Property(u => u.Id).HasColumnName("id");
        e.Property(u => u.TenantId).HasColumnName("tenant_id");
        e.Property(u => u.Username).HasColumnName("username").IsRequired();
        e.Property(u => u.PasswordHash).HasColumnName("password_hash").IsRequired();
        e.Property(u => u.IsGuest).HasColumnName("is_guest").HasDefaultValue(false);
        e.Property(u => u.CreatedAt).HasColumnName("created_at");
        e.Property(u => u.Theme).HasColumnName("theme").HasMaxLength(32);
        e.Property(u => u.Locale).HasColumnName("locale").HasMaxLength(8);

        // Lets rows that point to a user prove that they belong to the same tenant.
        e.HasAlternateKey(u => new { u.Id, u.TenantId }).HasName("AK_users_id_tenant_id");

        // Usernames are global: sign-in has no tenant yet and finds the tenant through the user.
        e.HasIndex(u => u.Username).IsUnique();
        e.HasIndex(u => u.TenantId);
        e.HasOne(u => u.Tenant)
            .WithMany(t => t.Users)
            .HasForeignKey(u => u.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
