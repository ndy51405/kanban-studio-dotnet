using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace KanbanStudio.Tests;

/// <summary>/api/boards: changing one card or column at a time, with versions (docs/DB_MIGRATION_PLAN.md, release R3).</summary>
public class BoardsApiTests
{
    private record FixedTenant(long? TenantId) : ITenantContext;

    private static KanbanDbContext OpenDb(CustomWebApplicationFactory factory) =>
        new(new DbContextOptionsBuilder<KanbanDbContext>().UseNpgsql(factory.ConnectionString).Options, new FixedTenant(null));

    /// <summary>One browser tab: a signed-in client and the address of its board.</summary>
    private record Tab(HttpClient Client, string Url)
    {
        public async Task<BoardView> LoadAsync() => (await Client.GetFromJsonAsync<BoardView>(Url))!;

        public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, uint? version = null) =>
            SendRawAsync(method, path, body, version == null ? null : $"\"{version}\"");

        public Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string path, object? body, string? ifMatch)
        {
            var request = new HttpRequestMessage(method, Url + path) { Content = body == null ? null : JsonContent.Create(body) };
            if (ifMatch != null) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
            return Client.SendAsync(request);
        }

        public Task<HttpResponseMessage> MoveAsync(CardView card, string columnId, string? beforeId, string? afterId) =>
            SendAsync(HttpMethod.Post, $"/cards/{card.Id}/move", new { columnId, beforeId, afterId }, card.Version);
    }

    private static async Task<Tab> OpenAsync(CustomWebApplicationFactory factory)
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        return new Tab(client, await FindBoardAsync(client));
    }

    private static async Task<string> FindBoardAsync(HttpClient client) =>
        $"/api/boards/{Assert.Single((await client.GetFromJsonAsync<List<BoardSummary>>("/api/boards"))!).Id}";

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private record ConflictBody<T>(string Detail, T Current);

    private static IReadOnlyList<string> CardsIn(BoardView board, string columnId) => board.Columns.Single(c => c.Id == columnId).CardIds;

    [Fact]
    public async Task Get_ReturnsTheBoard_WithVersions()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);

        var board = await tab.LoadAsync();

        var old = (await tab.Client.GetFromJsonAsync<BoardData>("/api/kanban"))!;
        Assert.Equal(old.Columns.Select(c => (c.Id, c.Title, string.Join(",", c.CardIds))), board.Columns.Select(c => (c.Id, c.Title, string.Join(",", c.CardIds))));
        Assert.Equal(old.Cards.Values.Select(c => (c.Id, c.Title, c.Details)).Order(), board.Cards.Values.Select(c => (c.Id, c.Title, c.Details)).Order());
        Assert.All(board.Columns, c => Assert.NotEqual(0u, c.Version));
        Assert.All(board.Cards.Values, c => Assert.NotEqual(0u, c.Version));
        Assert.Equal("col-discovery", board.Cards["card-3"].ColumnId);
    }

    [Fact]
    public async Task TwoTabs_ChangingDifferentCards_KeepBothChanges()
    {
        using var factory = new CustomWebApplicationFactory();
        var (one, two) = (await OpenAsync(factory), await OpenAsync(factory));
        var (seenByOne, seenByTwo) = (await one.LoadAsync(), await two.LoadAsync());

        await ReadAsync<CardView>(await one.SendAsync(HttpMethod.Patch, "/cards/card-1", new { title = "From one" }, seenByOne.Cards["card-1"].Version));
        await ReadAsync<CardView>(await two.SendAsync(HttpMethod.Patch, "/cards/card-2", new { title = "From two" }, seenByTwo.Cards["card-2"].Version));

        var board = await one.LoadAsync();
        Assert.Equal(("From one", "From two"), (board.Cards["card-1"].Title, board.Cards["card-2"].Title));
    }

    [Fact]
    public async Task TwoTabs_ChangingTheSameCard_TheLaterOneGets409WithTheCurrentCard()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);
        var stale = (await tab.LoadAsync()).Cards["card-1"];
        var saved = await tab.SendAsync(HttpMethod.Patch, "/cards/card-1", new { title = "First" }, stale.Version);
        var first = await ReadAsync<CardView>(saved);
        Assert.Equal($"\"{first.Version}\"", saved.Headers.ETag!.Tag);
        Assert.NotEqual(stale.Version, first.Version);

        HttpResponseMessage[] late =
        [
            await tab.SendAsync(HttpMethod.Patch, "/cards/card-1", new { title = "Second" }, stale.Version),
            await tab.MoveAsync(stale, "col-done", null, null),
            await tab.SendAsync(HttpMethod.Delete, "/cards/card-1", null, stale.Version),
        ];

        foreach (var response in late)
        {
            Assert.Equal(first, (await ReadAsync<ConflictBody<CardView>>(response, HttpStatusCode.Conflict)).Current);
        }
        Assert.Equal(first, (await tab.LoadAsync()).Cards["card-1"]);

        // With the version from the 409 it works.
        await ReadAsync<CardView>(await tab.SendAsync(HttpMethod.Patch, "/cards/card-1", new { title = "Second" }, first.Version));
    }

    [Fact]
    public async Task SimultaneousChangesToOneCard_LetExactlyOneThrough()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);
        var card = (await tab.LoadAsync()).Cards["card-1"];

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
            tab.SendAsync(HttpMethod.Patch, "/cards/card-1", new { title = $"Try {i}" }, card.Version)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Theory]
    [InlineData(null, HttpStatusCode.PreconditionRequired)]
    [InlineData("123", HttpStatusCode.BadRequest)]
    [InlineData("*", HttpStatusCode.BadRequest)]
    [InlineData("\"abc\"", HttpStatusCode.BadRequest)]
    public async Task EveryChange_NeedsAVersionInIfMatch(string? ifMatch, HttpStatusCode expected)
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);

        Assert.Equal(expected, (await tab.SendRawAsync(HttpMethod.Patch, "/cards/card-1", new { title = "x" }, ifMatch)).StatusCode);
        Assert.Equal(expected, (await tab.SendRawAsync(HttpMethod.Post, "/cards/card-1/move", new { columnId = "col-done" }, ifMatch)).StatusCode);
        Assert.Equal(expected, (await tab.SendRawAsync(HttpMethod.Delete, "/cards/card-1", null, ifMatch)).StatusCode);
        Assert.Equal(expected, (await tab.SendRawAsync(HttpMethod.Patch, "/columns/col-done", new { title = "x" }, ifMatch)).StatusCode);
    }

    [Fact]
    public async Task PatchCard_ChangesOnlyWhatIsSent_AndNullClears()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);
        await using var db = OpenDb(factory);
        var userId = await db.Users.IgnoreQueryFilters().Select(u => u.Id).SingleAsync();
        var before = (await tab.LoadAsync()).Cards["card-1"];

        var full = await ReadAsync<CardView>(await tab.SendAsync(HttpMethod.Patch, "/cards/card-1",
            new { priority = 2, assigneeId = userId, dueDate = "2027-01-31" }, before.Version));
        Assert.Equal(before with { Priority = 2, AssigneeId = userId, DueDate = new DateOnly(2027, 1, 31), Version = full.Version }, full);

        var cleared = await ReadAsync<CardView>(await tab.SendAsync(HttpMethod.Patch, "/cards/card-1",
            new { priority = (int?)null, dueDate = (string?)null }, full.Version));
        Assert.Equal(full with { Priority = null, DueDate = null, Version = cleared.Version }, cleared);
        Assert.Equal(cleared, (await tab.LoadAsync()).Cards["card-1"]);
    }

    [Theory]
    [InlineData("""{"title":" "}""")]
    [InlineData("""{"title":null}""")]
    [InlineData("""{"priority":5}""")]
    [InlineData("""{"assigneeId":999999}""")]
    [InlineData("""{"dueDate":"tomorrow"}""")]
    [InlineData("null")]
    public async Task PatchCard_RefusesInvalidValues(string body)
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);
        var before = (await tab.LoadAsync()).Cards["card-1"];

        var response = await tab.SendAsync(HttpMethod.Patch, "/cards/card-1", JsonSerializer.Deserialize<JsonElement>(body), before.Version);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(before, (await tab.LoadAsync()).Cards["card-1"]);
    }

    [Fact]
    public async Task PatchCard_RefusesTextOverTheLimit_AndAssigneesOfOtherTenants()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);
        await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new RegisterRequest { Username = "alice", Password = "alice-password-123" });
        await using var db = OpenDb(factory);
        var alice = await db.Users.IgnoreQueryFilters().Where(u => u.Username == "alice").Select(u => u.Id).SingleAsync();
        var version = (await tab.LoadAsync()).Cards["card-1"].Version;

        foreach (var body in new object[] { new { title = new string('x', 201) }, new { details = new string('x', 2001) }, new { assigneeId = alice } })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await tab.SendAsync(HttpMethod.Patch, "/cards/card-1", body, version)).StatusCode);
        }
    }

    [Fact]
    public async Task CreateCard_AddsItAtTheEnd()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);

        var named = await ReadAsync<CardView>(await tab.SendAsync(HttpMethod.Post, "/cards",
            new { id = "card-mine", columnId = "col-backlog", title = "Mine", details = "Text", priority = 1 }), HttpStatusCode.Created);
        var unnamed = await ReadAsync<CardView>(await tab.SendAsync(HttpMethod.Post, "/cards",
            new { columnId = "col-backlog", title = "Theirs" }), HttpStatusCode.Created);

        var board = await tab.LoadAsync();
        Assert.Equal(["card-1", "card-2", "card-mine", unnamed.Id], CardsIn(board, "col-backlog"));
        Assert.Equal(named, board.Cards["card-mine"]);
        Assert.Equal(("", (short?)null), (unnamed.Details, unnamed.Priority));

        // The version that came back can be used right away.
        Assert.Equal(HttpStatusCode.NoContent, (await tab.SendAsync(HttpMethod.Delete, "/cards/card-mine", null, named.Version)).StatusCode);
        Assert.DoesNotContain("card-mine", (await tab.LoadAsync()).Cards.Keys);
    }

    [Fact]
    public async Task CreateCard_RefusesAUsedId_AnUnknownColumn_AndInvalidValues()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);

        Assert.Equal(HttpStatusCode.Conflict, (await tab.SendAsync(HttpMethod.Post, "/cards", new { id = "card-1", columnId = "col-done", title = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tab.SendAsync(HttpMethod.Post, "/cards", new { columnId = "gone", title = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await tab.SendAsync(HttpMethod.Post, "/cards", new { columnId = "col-done" })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await tab.SendAsync(HttpMethod.Post, "/cards", new { id = new string('x', 65), columnId = "col-done", title = "x" })).StatusCode);
        Assert.Equal(8, (await tab.LoadAsync()).Cards.Count);
    }

    [Fact]
    public async Task SimultaneousCreates_CannotPassTheCardLimit()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);
        var ids = Enumerable.Range(0, 195).Select(i => $"card-{i}").ToList();
        (await tab.Client.PutAsJsonAsync("/api/kanban", new BoardData
        {
            Columns = [new() { Id = "a", Title = "A", CardIds = ids }],
            Cards = ids.ToDictionary(id => id, id => new Card { Id = id, Title = id }),
        })).EnsureSuccessStatusCode();

        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(i =>
            tab.SendAsync(HttpMethod.Post, "/cards", new { columnId = "a", title = $"New {i}" })));

        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal(200, (await tab.LoadAsync()).Cards.Count);
    }

    [Theory]
    [InlineData("card-1", "col-progress", null, "card-4", "card-1,card-4,card-5")] // top
    [InlineData("card-1", "col-progress", "card-4", "card-5", "card-4,card-1,card-5")] // middle
    [InlineData("card-1", "col-progress", "card-5", null, "card-4,card-5,card-1")] // bottom
    [InlineData("card-1", "col-progress", null, null, "card-4,card-5,card-1")] // no neighbours: the end
    [InlineData("card-1", "col-progress", "card-8", "card-5", "card-4,card-1,card-5")] // the first neighbour has left
    [InlineData("card-1", "col-progress", "card-8", "gone", "card-4,card-5,card-1")] // both have left
    [InlineData("card-5", "col-progress", null, "card-4", "card-5,card-4")] // within its column
    [InlineData("card-4", "col-progress", "card-4", "card-5", "card-4,card-5")] // next to itself
    public async Task MoveCard_PutsItBetweenItsNeighbours(string cardId, string columnId, string? beforeId, string? afterId, string expected)
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);
        var board = await tab.LoadAsync();

        var moved = await ReadAsync<CardView>(await tab.MoveAsync(board.Cards[cardId], columnId, beforeId, afterId));

        Assert.Equal(columnId, moved.ColumnId);
        var after = await tab.LoadAsync();
        Assert.Equal(expected.Split(','), CardsIn(after, columnId));
        Assert.Equal(moved, after.Cards[cardId]);
    }

    [Fact]
    public async Task MoveCard_UpdatesOneCardRow()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);
        var before = await tab.LoadAsync();

        await ReadAsync<CardView>(await tab.MoveAsync(before.Cards["card-1"], "col-progress", "card-4", "card-5"));

        // A row's version changes with any update to it.
        var after = await tab.LoadAsync();
        Assert.Equal(["card-1"], after.Cards.Values.Where(c => c.Version != before.Cards[c.Id].Version).Select(c => c.Id));
        Assert.Equal(before.Columns.Select(c => c.Version), after.Columns.Select(c => c.Version));
    }

    [Fact]
    public async Task SimultaneousMovesToOneSpot_AllLand()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);
        var board = await tab.LoadAsync();

        var responses = await Task.WhenAll(new[] { "card-1", "card-2", "card-3", "card-6", "card-7", "card-8" }
            .Select(id => tab.MoveAsync(board.Cards[id], "col-progress", "card-4", "card-5")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var cards = CardsIn(await tab.LoadAsync(), "col-progress");
        Assert.Equal(("card-4", "card-5", 8), (cards[0], cards[^1], cards.Count));
    }

    [Fact]
    public async Task MoveCard_WhenTheKeyWouldBeTooLong_SpreadsTheColumnOutAgain()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);
        await using var db = OpenDb(factory);
        // Two neighbours with no short key between them.
        var prefix = "a0" + new string('0', OrderKey.MaxLength - 3);
        await db.Cards.IgnoreQueryFilters().Where(c => c.PublicId == "card-4").ExecuteUpdateAsync(s => s.SetProperty(c => c.Position, prefix + "1"));
        await db.Cards.IgnoreQueryFilters().Where(c => c.PublicId == "card-5").ExecuteUpdateAsync(s => s.SetProperty(c => c.Position, prefix + "2"));

        await ReadAsync<CardView>(await tab.MoveAsync((await tab.LoadAsync()).Cards["card-1"], "col-progress", "card-4", "card-5"));

        Assert.Equal(["card-4", "card-1", "card-5"], CardsIn(await tab.LoadAsync(), "col-progress"));
        Assert.Equal(["a0", "a1", "a2"], await db.Cards.IgnoreQueryFilters().Where(c => c.Column.PublicId == "col-progress")
            .OrderBy(c => c.Position).Select(c => c.Position).ToListAsync());
    }

    [Fact]
    public async Task Columns_CanBeAddedAndChanged()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);

        var created = await ReadAsync<ColumnView>(await tab.SendAsync(HttpMethod.Post, "/columns", new { id = "col-new", title = "New", wipLimit = 3 }), HttpStatusCode.Created);
        Assert.Equal(("col-new", 3), ((await tab.LoadAsync()).Columns[^1].Id, created.WipLimit));

        var renamed = await ReadAsync<ColumnView>(await tab.SendAsync(HttpMethod.Patch, "/columns/col-new", new { title = "Renamed" }, created.Version));
        Assert.Equal(created with { Title = "Renamed", Version = renamed.Version }, renamed);

        var late = await tab.SendAsync(HttpMethod.Patch, "/columns/col-new", new { title = "Late" }, created.Version);
        Assert.Equal(renamed, (await ReadAsync<ConflictBody<ColumnView>>(late, HttpStatusCode.Conflict)).Current);

        Assert.Null((await ReadAsync<ColumnView>(await tab.SendAsync(HttpMethod.Patch, "/columns/col-new", new { wipLimit = (int?)null }, renamed.Version))).WipLimit);
        Assert.Equal(HttpStatusCode.Conflict, (await tab.SendAsync(HttpMethod.Post, "/columns", new { id = "col-new", title = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await tab.SendAsync(HttpMethod.Post, "/columns", new { title = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await tab.SendAsync(HttpMethod.Post, "/columns", new { title = "x", wipLimit = 0 })).StatusCode);
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await tab.SendAsync(HttpMethod.Post, "/columns", new { title = "More" })).StatusCode);
        }
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await tab.SendAsync(HttpMethod.Post, "/columns", new { title = "The 11th" })).StatusCode);
    }

    [Fact]
    public async Task WholeBoardWrites_KeepTheVersionsAndOrderOfRowsTheyDoNotChange()
    {
        using var factory = new CustomWebApplicationFactory();
        var tab = await OpenAsync(factory);
        // Leaves a sort key between two others in col-progress.
        await ReadAsync<CardView>(await tab.MoveAsync((await tab.LoadAsync()).Cards["card-1"], "col-progress", "card-4", "card-5"));
        var before = await tab.LoadAsync();

        var old = (await tab.Client.GetFromJsonAsync<BoardData>("/api/kanban"))!;
        old.Cards["card-2"].Title = "From an old tab";
        (await tab.Client.PutAsJsonAsync("/api/kanban", old)).EnsureSuccessStatusCode();

        var after = await tab.LoadAsync();
        Assert.Equal(["card-2"], after.Cards.Values.Where(c => c.Version != before.Cards[c.Id].Version).Select(c => c.Id));
        Assert.Equal(["card-4", "card-1", "card-5"], CardsIn(after, "col-progress"));
    }

    [Fact]
    public async Task AnotherTenantsBoard_CannotBeSeenOrChanged()
    {
        using var factory = new CustomWebApplicationFactory();
        var owner = await OpenAsync(factory);
        var before = await owner.LoadAsync();
        await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new RegisterRequest { Username = "alice", Password = "alice-password-123" });
        var alice = await factory.CreateClientForAsync("alice", "alice-password-123");
        Assert.NotEqual(owner.Url, await FindBoardAsync(alice));
        var intruder = owner with { Client = alice };
        var version = before.Cards["card-1"].Version;

        HttpResponseMessage[] responses =
        [
            await intruder.SendAsync(HttpMethod.Get, "", null),
            await intruder.SendAsync(HttpMethod.Post, "/cards", new { columnId = "col-done", title = "x" }),
            await intruder.SendAsync(HttpMethod.Patch, "/cards/card-1", new { title = "x" }, version),
            await intruder.MoveAsync(before.Cards["card-1"], "col-done", null, null),
            await intruder.SendAsync(HttpMethod.Delete, "/cards/card-1", null, version),
            await intruder.SendAsync(HttpMethod.Post, "/columns", new { title = "x" }),
            await intruder.SendAsync(HttpMethod.Patch, "/columns/col-done", new { title = "x" }, before.Columns[4].Version),
        ];

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        Assert.Equal(JsonSerializer.Serialize(before), JsonSerializer.Serialize(await owner.LoadAsync()));
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/boards")).StatusCode);
    }
}
