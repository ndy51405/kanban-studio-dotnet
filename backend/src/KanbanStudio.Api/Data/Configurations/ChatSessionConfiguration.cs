using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KanbanStudio.Api.Data.Configurations;

public class ChatSessionConfiguration : IEntityTypeConfiguration<ChatSession>
{
    public void Configure(EntityTypeBuilder<ChatSession> e)
    {
        e.ToTable("chat_sessions");
        e.HasKey(s => s.Id);
        e.Property(s => s.Id).HasColumnName("id");
        e.Property(s => s.TenantId).HasColumnName("tenant_id");
        e.Property(s => s.BoardId).HasColumnName("board_id");
        e.Property(s => s.UserId).HasColumnName("user_id");
        e.Property(s => s.Title).HasColumnName("title").HasMaxLength(200);
        e.Property(s => s.CreatedAt).HasColumnName("created_at");
        e.Property(s => s.UpdatedAt).HasColumnName("updated_at");

        e.HasAlternateKey(s => new { s.Id, s.TenantId }).HasName("AK_chat_sessions_id_tenant_id");
        e.HasIndex(s => s.BoardId);
        e.HasIndex(s => new { s.UserId, s.UpdatedAt }).IsDescending(false, true);

        e.HasOne(s => s.Board)
            .WithMany()
            .HasForeignKey(s => new { s.BoardId, s.TenantId })
            .HasPrincipalKey(b => new { b.Id, b.TenantId })
            .HasConstraintName("FK_chat_sessions_boards")
            .OnDelete(DeleteBehavior.Cascade);

        e.HasOne(s => s.User)
            .WithMany()
            .HasForeignKey(s => new { s.UserId, s.TenantId })
            .HasPrincipalKey(u => new { u.Id, u.TenantId })
            .HasConstraintName("FK_chat_sessions_users")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
