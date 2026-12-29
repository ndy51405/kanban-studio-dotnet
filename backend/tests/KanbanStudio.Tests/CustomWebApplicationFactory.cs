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
        var container = new PostgreSqlBuilder("postgres:18").Build();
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

    /// <summary>Per-minute limits; high by default so ordinary tests never hit them.</summary>
    public int AuthPerMinute { get; init; } = 1000;
    public int ChatPerMinute { get; init; } = 1000;
    public int ChatPerIpPerMinute { get; init; } = 1000;

    /// <summary>Daily AI quotas; high by default so ordinary tests never hit them.</summary>
    public int AiDailyPerTenant { get; init; } = 1000;
    public int AiDailyGlobal { get; init; } = 100000;
    public int AiDailyPerGuestTenant { get; init; } = 1000;

    /// <summary>Guests one IP may create per day; high by default (every test client shares one address).</summary>
    public int GuestsPerIpPerDay { get; init; } = 1000;

    /// <summary>The host environment; Development (the default) seeds the default user.</summary>
    public string Environment { get; init; } = "Development";

    /// <summary>A database of its own for each factory; the app's migrations create it on startup.</summary>
    public string ConnectionString { get; } = TestPostgres.ConnectionStringFor($"test_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environment);
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        if (Environment != "Development")
        {
            // Required outside Development.
            builder.UseSetting("Jwt:SigningKey", "test-signing-key-for-non-development-hosts");
        }
        builder.UseSetting("RateLimiting:AuthPerMinute", AuthPerMinute.ToString());
        builder.UseSetting("RateLimiting:ChatPerMinute", ChatPerMinute.ToString());
        builder.UseSetting("AiLimits:ChatPerIpPerMinute", ChatPerIpPerMinute.ToString());
        builder.UseSetting("AiLimits:DailyPerTenant", AiDailyPerTenant.ToString());
        builder.UseSetting("AiLimits:DailyGlobal", AiDailyGlobal.ToString());
        builder.UseSetting("AiLimits:DailyPerGuestTenant", AiDailyPerGuestTenant.ToString());
        builder.UseSetting("RateLimiting:GuestsPerIpPerDay", GuestsPerIpPerDay.ToString());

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

    /// <summary>
    /// Closes this database's pooled connections. Npgsql would keep them open for minutes after the test, and together
    /// the finished tests would use up the shared container's connection limit.
    /// </summary>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            using var connection = new NpgsqlConnection(ConnectionString);
            NpgsqlConnection.ClearPool(connection);
        }
    }
}
