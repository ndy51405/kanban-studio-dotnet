using KanbanStudio.Api.Data.Repositories;
using Microsoft.EntityFrameworkCore;

namespace KanbanStudio.Api.Data;

public static class DatabaseServiceCollectionExtensions
{
    /// <summary>
    /// Registers the EF Core DbContext and repositories.
    /// Uses PostgreSQL when <c>ConnectionStrings:Default</c> is set, otherwise a local SQLite file
    /// (<c>DATABASE_PATH</c>, or <c>data/pm.db</c> found by walking up from the working directory).
    /// </summary>
    public static IServiceCollection AddKanbanDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");

        services.AddDbContext<KanbanDbContext>(options =>
        {
            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                options.UseNpgsql(connectionString);
            }
            else
            {
                var dbPath = ResolveSqlitePath(configuration["DATABASE_PATH"]);
                var dir = Path.GetDirectoryName(dbPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                options.UseSqlite($"Data Source={dbPath}");
            }
        });

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IBoardRepository, BoardRepository>();

        return services;
    }

    private static string ResolveSqlitePath(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return configuredPath;
        }

        if (Directory.Exists("/app/data"))
        {
            return "/app/data/pm.db";
        }

        foreach (var startDir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var current = new DirectoryInfo(startDir);
            while (current != null)
            {
                var candidate = Path.Combine(current.FullName, "data");
                if (Directory.Exists(candidate))
                {
                    return Path.Combine(candidate, "pm.db");
                }
                current = current.Parent;
            }
        }

        return Path.Combine(Directory.GetCurrentDirectory(), "data", "pm.db");
    }
}
