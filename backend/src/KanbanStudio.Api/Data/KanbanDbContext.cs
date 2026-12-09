using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace KanbanStudio.Api.Data;

public class KanbanDbContext : DbContext
{
    public KanbanDbContext(DbContextOptions<KanbanDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Board> Boards => Set<Board>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Picks up every IEntityTypeConfiguration<T> in Data/Configurations.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(KanbanDbContext).Assembly);

        // Provider-specific settings that need Database, which configuration classes can't access.
        if (Database.IsNpgsql())
        {
            modelBuilder.Entity<Board>().Property(b => b.BoardJson).HasColumnType("jsonb");
        }
    }
}
