using System.Net;
using System.Net.Http.Json;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Models;
using Microsoft.Extensions.DependencyInjection;

namespace KanbanStudio.Tests;

public class ResetTests
{
    private static async Task EmptyBoardAsync(CustomWebApplicationFactory factory, HttpClient client)
    {
        var board = await client.GetFromJsonAsync<BoardData>("/api/kanban");
        board!.Cards.Clear();
        board.Columns.ForEach(c => c.CardIds.Clear());
        await factory.ReplaceBoardAsync(client, board);
    }

    [Fact]
    public async Task Reset_RestoresTheSampleBoard()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();
        await EmptyBoardAsync(factory, client);

        var response = await client.PostAsync("/api/kanban/reset", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var returned = await response.Content.ReadFromJsonAsync<BoardData>();
        Assert.Equal(8, returned!.Cards.Count);
        var stored = await client.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Equal(8, stored!.Cards.Count);
        Assert.Equal("Align roadmap themes", stored.Cards["card-1"].Title);
    }

    [Fact]
    public async Task Reset_LeavesOtherTenantsAlone()
    {
        using var factory = new CustomWebApplicationFactory();
        var userClient = await factory.CreateAuthenticatedClientAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KanbanDbContext>();
            TenantProvisioning.AddTenantWithOwner(db, "alice", PasswordHasher.Hash("alice-password"));
            await db.SaveChangesAsync();
        }
        var aliceClient = await factory.CreateClientForAsync("alice", "alice-password");
        await EmptyBoardAsync(factory, aliceClient);

        (await userClient.PostAsync("/api/kanban/reset", null)).EnsureSuccessStatusCode();

        var aliceBoard = await aliceClient.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Empty(aliceBoard!.Cards);
    }

    [Fact]
    public async Task Reset_WithoutToken_Returns401()
    {
        using var factory = new CustomWebApplicationFactory();
        var response = await factory.CreateClient().PostAsync("/api/kanban/reset", null);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
