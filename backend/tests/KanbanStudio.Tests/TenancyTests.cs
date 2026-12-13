using System.Net;
using System.Net.Http.Json;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace KanbanStudio.Tests;

public class TenancyTests
{
    private static async Task AddTenantAsync(CustomWebApplicationFactory factory, string username, string password)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KanbanDbContext>();
        TenantProvisioning.AddTenantWithOwner(db, username, PasswordHasher.Hash(password));
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Tenants_SeeOnlyTheirOwnBoard()
    {
        using var factory = new CustomWebApplicationFactory();
        var userClient = await factory.CreateAuthenticatedClientAsync();
        await AddTenantAsync(factory, "alice", "alice-password");
        var aliceClient = await factory.CreateClientForAsync("alice", "alice-password");

        // alice empties her board
        var aliceBoard = await aliceClient.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.NotNull(aliceBoard);
        aliceBoard.Cards.Clear();
        aliceBoard.Columns.ForEach(c => c.CardIds.Clear());
        var put = await aliceClient.PutAsJsonAsync("/api/kanban", aliceBoard);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        // user's board still has the sample cards; alice's is empty
        var userBoard = await userClient.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Equal(8, userBoard!.Cards.Count);
        var aliceAgain = await aliceClient.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Empty(aliceAgain!.Cards);
    }

    [Fact]
    public async Task WithoutTenant_TenantOwnedQueriesReturnNothing()
    {
        using var factory = new CustomWebApplicationFactory();
        _ = factory.CreateClient();

        // No request, so no tenant: the filters must fail closed.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KanbanDbContext>();

        Assert.Equal(0, await db.Boards.CountAsync());
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(1, await db.Boards.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task AddTenantsMigration_GivesExistingUsersTheirOwnTenant()
    {
        using var factory = new CustomWebApplicationFactory();
        await using var db = new KanbanDbContext(
            new DbContextOptionsBuilder<KanbanDbContext>().UseNpgsql(factory.ConnectionString).Options);
        var migrator = db.GetService<IMigrator>();

        // A database as it was before tenants: one user owning one board.
        var initialCreate = db.Database.GetMigrations().Single(m => m.EndsWith("_InitialCreate"));
        await migrator.MigrateAsync(initialCreate);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO users (username, password_hash, created_at) VALUES ('legacy', 'x:y', now());
            INSERT INTO boards (user_id, board_json, updated_at)
                SELECT id, '{{"columns":[],"cards":{{}}}}', now() FROM users WHERE username = 'legacy';
            """);

        await migrator.MigrateAsync();

        var user = await db.Users.IgnoreQueryFilters().Include(u => u.Tenant).SingleAsync(u => u.Username == "legacy");
        var board = await db.Boards.IgnoreQueryFilters().SingleAsync();
        Assert.Equal("legacy's workspace", user.Tenant.Name);
        Assert.Equal(user.TenantId, board.TenantId);

        // The identity sequence moved past the copied ids, so new tenants still get fresh ids.
        TenantProvisioning.AddTenantWithOwner(db, "newcomer", "x:y");
        await db.SaveChangesAsync();
        Assert.Equal(2, await db.Tenants.CountAsync());
    }
}
