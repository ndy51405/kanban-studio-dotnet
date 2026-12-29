using System.Net.Http.Json;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Data.Repositories;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace KanbanStudio.Tests;

public static class TestBoards
{
    private record FixedTenant(long? TenantId) : ITenantContext;

    /// <summary>
    /// Replaces the whole board of the tenant <paramref name="client"/> is signed in to, the way an AI change does.
    /// There is no endpoint for it.
    /// </summary>
    public static async Task ReplaceBoardAsync(this CustomWebApplicationFactory factory, HttpClient client, BoardData board)
    {
        var boardId = (await client.GetFromJsonAsync<List<BoardSummary>>("/api/boards"))!.Single().Id;
        var options = new DbContextOptionsBuilder<KanbanDbContext>().UseNpgsql(factory.ConnectionString).Options;
        await using var all = new KanbanDbContext(options, new FixedTenant(null));
        var tenantId = await all.Boards.IgnoreQueryFilters().Where(b => b.Id == boardId).Select(b => b.TenantId).SingleAsync();

        await using var db = new KanbanDbContext(options, new FixedTenant(tenantId));
        Assert.True(await new BoardRepository(db).UpdateFromAiAsync(board));
    }
}
