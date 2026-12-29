using KanbanStudio.Api.Data.Repositories;
using Microsoft.EntityFrameworkCore;

namespace KanbanStudio.Api.Data;

public static class DatabaseServiceCollectionExtensions
{
    /// <summary>
    /// Registers the PostgreSQL DbContext and repositories. The connection string comes from
    /// <c>ConnectionStrings:Default</c> (appsettings.Development.json points it at the docker-compose database).
    /// </summary>
    public static IServiceCollection AddKanbanDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Default must be set.");
        }

        services.AddDbContext<KanbanDbContext>(options => options.UseNpgsql(connectionString));

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IBoardRepository, BoardRepository>();
        services.AddScoped<BoardEditor>();

        return services;
    }
}
