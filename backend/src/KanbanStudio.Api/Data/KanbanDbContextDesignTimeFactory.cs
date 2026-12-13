using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace KanbanStudio.Api.Data;

/// <summary>
/// Lets <c>dotnet ef migrations add</c> build the model without starting the app or reaching a database.
/// <c>dotnet ef database update</c> uses the connection string from <c>ConnectionStrings__Default</c> when set.
/// </summary>
public class KanbanDbContextDesignTimeFactory : IDesignTimeDbContextFactory<KanbanDbContext>
{
    public KanbanDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Database=kanban;Username=kanban;Password=kanban_dev";

        var options = new DbContextOptionsBuilder<KanbanDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new KanbanDbContext(options);
    }
}
