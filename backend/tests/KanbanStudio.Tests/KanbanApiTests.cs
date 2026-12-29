using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KanbanStudio.Tests;

public class KanbanApiTests
{
    [Fact]
    public async Task Startup_AppliesAllMigrations()
    {
        using var factory = new CustomWebApplicationFactory();
        _ = factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KanbanDbContext>();
        var pending = await db.Database.GetPendingMigrationsAsync();
        var applied = await db.Database.GetAppliedMigrationsAsync();

        Assert.Empty(pending);
        Assert.Equal(db.Database.GetMigrations(), applied);
    }

    [Fact]
    public async Task GetKanban_ReturnsSeededColumnsAndCards()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/api/kanban");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var board = await response.Content.ReadFromJsonAsync<BoardData>();
        Assert.NotNull(board);
        Assert.Equal(5, board.Columns.Count);
        Assert.Equal(8, board.Cards.Count);

        var columnIds = board.Columns.Select(c => c.Id).ToList();
        Assert.Equal(new[] { "col-backlog", "col-discovery", "col-progress", "col-review", "col-done" }, columnIds);

        Assert.True(board.Cards.ContainsKey("card-1"));
        Assert.Equal("Align roadmap themes", board.Cards["card-1"].Title);
    }

    [Fact]
    public async Task PutKanban_IsGone()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();
        var board = await client.GetFromJsonAsync<BoardData>("/api/kanban");

        var response = await client.PutAsJsonAsync("/api/kanban", board);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
