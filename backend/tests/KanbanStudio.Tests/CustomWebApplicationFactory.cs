using KanbanStudio.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace KanbanStudio.Tests;

/// <summary>
/// One PostgreSQL container (Testcontainers) for the whole test run; Docker must be running.
/// </summary>
internal static class TestPostgres
{
    private static readonly Lazy<Task<PostgreSqlContainer>> Container = new(async () =>
    {
        var container = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await container.StartAsync();
        return container;
    });

    public static string ConnectionStringFor(string database)
    {
        var baseConnectionString = Container.Value.GetAwaiter().GetResult().GetConnectionString();
        return new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = database }.ConnectionString;
    }
}

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    public IAIChatService? MockChatService { get; set; }

    /// <summary>A database of its own for each factory; the app's migrations create it on startup.</summary>
    public string ConnectionString { get; } = TestPostgres.ConnectionStringFor($"test_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);

        builder.ConfigureServices(services =>
        {
            if (MockChatService != null)
            {
                var chatDescriptor = services.SingleOrDefault(d => d.ServiceType == typeof(IAIChatService));
                if (chatDescriptor != null)
                {
                    services.Remove(chatDescriptor);
                }
                services.AddSingleton(MockChatService);
            }
        });
    }
}
