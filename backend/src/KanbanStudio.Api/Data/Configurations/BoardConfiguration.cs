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
        e.Property(b => b.UserId).HasColumnName("user_id");
        e.Property(b => b.UpdatedAt).HasColumnName("updated_at");
        e.Property(b => b.BoardJson).HasColumnName("board_json").HasColumnType("jsonb").IsRequired();

        e.HasIndex(b => b.UserId).IsUnique();
        e.HasOne(b => b.User)
            .WithOne(u => u.Board)
            .HasForeignKey<Board>(b => b.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
