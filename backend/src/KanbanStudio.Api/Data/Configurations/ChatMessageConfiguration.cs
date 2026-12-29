using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KanbanStudio.Api.Data.Configurations;

public class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> e)
    {
        e.ToTable("chat_messages", t => t.HasCheckConstraint("CK_chat_messages_role", "role IN ('user', 'assistant')"));
        e.HasKey(m => m.Id);
        e.Property(m => m.Id).HasColumnName("id");
        e.Property(m => m.TenantId).HasColumnName("tenant_id");
        e.Property(m => m.SessionId).HasColumnName("session_id");
        e.Property(m => m.Role).HasColumnName("role").HasMaxLength(16);
        e.Property(m => m.Content).HasColumnName("content");
        e.Property(m => m.PromptTokens).HasColumnName("prompt_tokens");
        e.Property(m => m.CandidatesTokens).HasColumnName("candidates_tokens");
        e.Property(m => m.CreatedAt).HasColumnName("created_at");

        // Messages are read per session in id order.
        e.HasIndex(m => new { m.SessionId, m.Id });

        e.HasOne(m => m.Session)
            .WithMany(s => s.Messages)
            .HasForeignKey(m => new { m.SessionId, m.TenantId })
            .HasPrincipalKey(s => new { s.Id, s.TenantId })
            .HasConstraintName("FK_chat_messages_chat_sessions")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
