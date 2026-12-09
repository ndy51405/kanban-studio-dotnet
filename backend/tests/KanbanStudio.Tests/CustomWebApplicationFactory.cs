using KanbanStudio.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace KanbanStudio.Tests;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath;
    public IAIChatService? MockChatService { get; set; }

    public CustomWebApplicationFactory(string? dbPath = null)
    {
        _dbPath = dbPath ?? Path.Combine(Path.GetTempPath(), $"test_pm_{Guid.NewGuid()}.db");
    }

    public string DbPath => _dbPath;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Force the SQLite provider with a per-factory temp file, even if a Postgres
        // connection string is present in the environment.
        builder.UseSetting("ConnectionStrings:Default", "");
        builder.UseSetting("DATABASE_PATH", _dbPath);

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

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(_dbPath))
            {
                File.Delete(_dbPath);
            }
        }
        catch
        {
            // Ignore cleanup failures in test temp files
        }
    }
}
