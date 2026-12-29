using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KanbanStudio.Api.Data.Configurations;

public class BoardConfiguration : IEntityTypeConfiguration<Board>
{
    public void Configure(EntityTypeBuilder<Board> e)
    {
        e.ToTable("boards");
        e.HasKey(b => b.Id);
        e.Property(b => b.Id).HasColumnName("id");
        e.Property(b => b.TenantId).HasColumnName("tenant_id");
        e.Property(b => b.Name).HasColumnName("name").HasMaxLength(100).HasDefaultValue("Kanban Studio");
        e.Property(b => b.UpdatedAt).HasColumnName("updated_at");
        e.Property(b => b.PreviousBoardJson).HasColumnName("previous_board_json").HasColumnType("jsonb");
        e.Property(b => b.BoardJson).HasColumnName("board_json").HasColumnType("jsonb").IsRequired();

        // Lets child rows prove that they belong to the same tenant as their board.
        e.HasAlternateKey(b => new { b.Id, b.TenantId }).HasName("AK_boards_id_tenant_id");
        e.HasIndex(b => b.TenantId).IsUnique();
        e.HasOne(b => b.Tenant)
            .WithOne(t => t.Board)
            .HasForeignKey<Board>(b => b.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
