using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KanbanStudio.Api.Data.Configurations;

public class BoardColumnConfiguration : IEntityTypeConfiguration<BoardColumn>
{
    public void Configure(EntityTypeBuilder<BoardColumn> e)
    {
        e.ToTable("board_columns", t => t.HasCheckConstraint("CK_board_columns_wip_limit", "wip_limit > 0"));
        e.HasKey(c => c.Id);
        e.Property(c => c.Id).HasColumnName("id");
        e.Property(c => c.TenantId).HasColumnName("tenant_id");
        e.Property(c => c.BoardId).HasColumnName("board_id");
        e.Property(c => c.PublicId).HasColumnName("public_id").HasMaxLength(64);
        e.Property(c => c.Title).HasColumnName("title").HasMaxLength(100);
        e.Property(c => c.Position).HasColumnName("position").HasMaxLength(64).UseCollation("C");
        e.Property(c => c.WipLimit).HasColumnName("wip_limit");
        e.Property(c => c.CreatedAt).HasColumnName("created_at");
        e.Property(c => c.UpdatedAt).HasColumnName("updated_at");

        // Lets cards prove that their column is on the same board.
        e.HasAlternateKey(c => new { c.Id, c.BoardId }).HasName("AK_board_columns_id_board_id");
        e.HasIndex(c => new { c.BoardId, c.PublicId }).IsUnique().HasDatabaseName("UQ_board_columns_board_id_public_id");
        // (board_id, position) is unique too, but DEFERRABLE, which EF Core cannot express: see the AddBoardTables migration.

        e.HasOne(c => c.Board)
            .WithMany(b => b.Columns)
            .HasForeignKey(c => new { c.BoardId, c.TenantId })
            .HasPrincipalKey(b => new { b.Id, b.TenantId })
            .HasConstraintName("FK_board_columns_boards")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
