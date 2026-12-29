using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KanbanStudio.Api.Data.Configurations;

public class CardConfiguration : IEntityTypeConfiguration<Card>
{
    public void Configure(EntityTypeBuilder<Card> e)
    {
        e.ToTable("cards", t => t.HasCheckConstraint("CK_cards_priority", "priority BETWEEN 1 AND 4"));
        e.HasKey(c => c.Id);
        e.Property(c => c.Id).HasColumnName("id");
        e.Property(c => c.TenantId).HasColumnName("tenant_id");
        e.Property(c => c.BoardId).HasColumnName("board_id");
        e.Property(c => c.ColumnId).HasColumnName("column_id");
        e.Property(c => c.PublicId).HasColumnName("public_id").HasMaxLength(64);
        e.Property(c => c.Title).HasColumnName("title").HasMaxLength(200);
        e.Property(c => c.Details).HasColumnName("details").HasMaxLength(2000).HasDefaultValue("");
        e.Property(c => c.Position).HasColumnName("position").HasMaxLength(64).UseCollation("C");
        e.Property(c => c.Priority).HasColumnName("priority");
        e.Property(c => c.AssigneeId).HasColumnName("assignee_id");
        e.Property(c => c.DueDate).HasColumnName("due_date");
        e.Property(c => c.CreatedAt).HasColumnName("created_at");
        e.Property(c => c.UpdatedAt).HasColumnName("updated_at");

        e.HasIndex(c => new { c.BoardId, c.PublicId }).IsUnique().HasDatabaseName("UQ_cards_board_id_public_id");
        e.HasIndex(c => c.AssigneeId).HasFilter("assignee_id IS NOT NULL");
        // (column_id, position) is unique too, but DEFERRABLE, which EF Core cannot express: see the AddBoardTables migration.

        e.HasOne(c => c.Board)
            .WithMany(b => b.Cards)
            .HasForeignKey(c => new { c.BoardId, c.TenantId })
            .HasPrincipalKey(b => new { b.Id, b.TenantId })
            .HasConstraintName("FK_cards_boards")
            .OnDelete(DeleteBehavior.Cascade);

        // The column is always on the same board, and a column that still has cards cannot be deleted.
        e.HasOne(c => c.Column)
            .WithMany()
            .HasForeignKey(c => new { c.ColumnId, c.BoardId })
            .HasPrincipalKey(c => new { c.Id, c.BoardId })
            .HasConstraintName("FK_cards_board_columns")
            .OnDelete(DeleteBehavior.NoAction);

        // The assignee is always in the same tenant. The migration narrows SET NULL to assignee_id only.
        e.HasOne(c => c.Assignee)
            .WithMany()
            .HasForeignKey(c => new { c.AssigneeId, c.TenantId })
            .HasPrincipalKey(u => new { u.Id, u.TenantId })
            .HasConstraintName("FK_cards_users_assignee")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
