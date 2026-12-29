using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Data.Entities;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;
using KanbanStudio.Api.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ApiCard = KanbanStudio.Api.Models.Card;
using ApiChatMessage = KanbanStudio.Api.Models.ChatMessage;

namespace KanbanStudio.Tests;

/// <summary>
/// Release R1 of docs/DB_MIGRATION_PLAN.md: every write to a board goes to board_json and to the board_columns and
/// cards tables, and both always hold the same board.
/// </summary>
public class BoardTablesTests
{
    private record FixedTenant(long? TenantId) : ITenantContext;

    private class FakeChatService(Func<BoardData, BoardData> change) : IAIChatService
    {
        public Task<AIChatResponse> ChatAsync(string message, List<ApiChatMessage> history, BoardData currentBoard, string locale, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AIChatResponse { Reply = "Done", Board = change(currentBoard) });
    }

    private static KanbanDbContext OpenDb(CustomWebApplicationFactory factory, long? tenantId = null) =>
        new(new DbContextOptionsBuilder<KanbanDbContext>().UseNpgsql(factory.ConnectionString).Options, new FixedTenant(tenantId));

    /// <summary>
    /// Rebuilds every board from the tables and compares it with board_json, using the same query the R2 backfill will
    /// use to decide whether it may go on (docs/DB_MIGRATION_PLAN.md, section 7, M2).
    /// </summary>
    private static async Task AssertTablesMatchJsonAsync(CustomWebApplicationFactory factory, int boards = 1)
    {
        await using var db = OpenDb(factory);
        Assert.Equal(boards, await db.Boards.IgnoreQueryFilters().CountAsync());
        var mismatches = await db.Database.SqlQueryRaw<long>("""
            SELECT b.id AS "Value"
            FROM boards b
            WHERE b.board_json IS DISTINCT FROM jsonb_build_object(
                'columns', (SELECT coalesce(jsonb_agg(jsonb_build_object(
                        'id', bc.public_id, 'title', bc.title,
                        'cardIds', (SELECT coalesce(jsonb_agg(ca.public_id ORDER BY ca.position), '[]')
                                    FROM cards ca WHERE ca.column_id = bc.id)) ORDER BY bc.position), '[]')
                    FROM board_columns bc WHERE bc.board_id = b.id),
                'cards', (SELECT coalesce(jsonb_object_agg(ca.public_id, jsonb_build_object(
                        'id', ca.public_id, 'title', ca.title, 'details', ca.details)), '{{}}')
                    FROM cards ca WHERE ca.board_id = b.id))
            """).ToListAsync();
        Assert.Empty(mismatches);
    }

    private static async Task<BoardData> GetBoardAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<BoardData>("/api/kanban"))!;

    private static async Task PutBoardAsync(HttpClient client, BoardData board) =>
        (await client.PutAsJsonAsync("/api/kanban", board)).EnsureSuccessStatusCode();

    private static async Task<HttpClient> StartAsGuestAsync(CustomWebApplicationFactory factory)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/guest", new GuestRequest { Locale = "zh-TW" });
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }

    /// <summary>
    /// Changes everything a board write can change: deletes a column after moving its card, deletes, adds, edits and
    /// swaps cards, and adds, renames and reorders columns.
    /// </summary>
    private static BoardData Rearrange(BoardData board)
    {
        var (backlog, discovery, progress) = (board.Columns[0], board.Columns[1], board.Columns[2]);
        board.Columns.Remove(discovery);
        progress.CardIds.Reverse();
        progress.CardIds.Insert(0, "card-3");
        backlog.CardIds.Remove("card-1");
        board.Cards.Remove("card-1");
        backlog.Title = "Renamed";
        board.Cards["card-2"].Details = "Edited";
        board.Cards["card-new"] = new ApiCard { Id = "card-new", Title = "New", Details = "" };
        board.Columns.Add(new Column { Id = "col-new", Title = "New", CardIds = ["card-new"] });
        board.Columns.Reverse();
        return board;
    }

    [Fact]
    public async Task EveryNewTenant_GetsItsBoardInTheTables()
    {
        using var factory = new CustomWebApplicationFactory();
        _ = factory.CreateClient();
        await AssertTablesMatchJsonAsync(factory); // the seeded Development user

        var guest = await StartAsGuestAsync(factory);
        await AssertTablesMatchJsonAsync(factory, boards: 2);

        // Registering while signed in to another tenant: the new rows belong to the new tenant, not the caller's.
        var register = await guest.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Username = "alice", Password = "alice-password-123" });
        Assert.True(register.IsSuccessStatusCode, $"register returned {register.StatusCode}");
        await AssertTablesMatchJsonAsync(factory, boards: 3);

        await using var db = OpenDb(factory);
        var perTenant = await db.Cards.IgnoreQueryFilters().GroupBy(c => c.TenantId).Select(g => g.Count()).ToListAsync();
        Assert.Equal([8, 8, 8], perTenant);
    }

    [Fact]
    public async Task Put_WritesTheTables()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        await PutBoardAsync(client, Rearrange(await GetBoardAsync(client)));
        await AssertTablesMatchJsonAsync(factory);

        var empty = await GetBoardAsync(client);
        empty.Cards.Clear();
        empty.Columns.ForEach(c => c.CardIds.Clear());
        await PutBoardAsync(client, empty);
        await AssertTablesMatchJsonAsync(factory);
    }

    [Fact]
    public async Task AiChange_Undo_AndReset_WriteTheTables()
    {
        using var factory = new CustomWebApplicationFactory { MockChatService = new FakeChatService(Rearrange) };
        var client = await factory.CreateAuthenticatedClientAsync();

        (await client.PostAsJsonAsync("/api/chat", new AIChatRequest { Message = "Rearrange" })).EnsureSuccessStatusCode();
        Assert.Contains("card-new", (await GetBoardAsync(client)).Cards.Keys);
        await AssertTablesMatchJsonAsync(factory);

        (await client.PostAsync("/api/kanban/undo-ai", null)).EnsureSuccessStatusCode();
        Assert.Contains("card-1", (await GetBoardAsync(client)).Cards.Keys);
        await AssertTablesMatchJsonAsync(factory);

        await PutBoardAsync(client, Rearrange(await GetBoardAsync(client)));
        (await client.PostAsJsonAsync("/api/kanban/reset", new ResetBoardRequest { Locale = "zh-TW" })).EnsureSuccessStatusCode();
        Assert.Equal("待辦", (await GetBoardAsync(client)).Columns[0].Title);
        await AssertTablesMatchJsonAsync(factory);
    }

    [Fact]
    public async Task AiBoard_WithMissingDetailsAndCardIds_IsStoredAsEmpty()
    {
        using var factory = new CustomWebApplicationFactory
        {
            MockChatService = new FakeChatService(board =>
            {
                board.Cards["card-1"].Details = null!;
                board.Columns.Add(new Column { Id = "col-new", Title = "New", CardIds = null! });
                return board;
            }),
        };
        var client = await factory.CreateAuthenticatedClientAsync();

        (await client.PostAsJsonAsync("/api/chat", new AIChatRequest { Message = "Go" })).EnsureSuccessStatusCode();

        Assert.Equal("", (await GetBoardAsync(client)).Cards["card-1"].Details);
        await AssertTablesMatchJsonAsync(factory);
    }

    [Fact]
    public async Task UndoWithNothingToUndo_ChangesNothing()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();
        await using var db = OpenDb(factory);
        var before = await db.Boards.IgnoreQueryFilters().Select(b => b.UpdatedAt).SingleAsync();

        var undo = await client.PostAsync("/api/kanban/undo-ai", null);

        Assert.Equal(HttpStatusCode.NotFound, undo.StatusCode);
        Assert.Equal(before, await db.Boards.IgnoreQueryFilters().Select(b => b.UpdatedAt).SingleAsync());
    }

    [Fact]
    public async Task Write_UpdatesRowsInPlace_AndKeepsWhatTheJsonDoesNotHave()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();
        await using var db = OpenDb(factory);
        await db.Cards.IgnoreQueryFilters().Where(c => c.PublicId == "card-4")
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Priority, (short)2));
        var before = await db.Cards.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(c => c.PublicId);

        await PutBoardAsync(client, Rearrange(await GetBoardAsync(client)));

        var after = await db.Cards.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(c => c.PublicId);
        Assert.Equal(before["card-4"].Id, after["card-4"].Id);
        Assert.Equal((short)2, after["card-4"].Priority);
        Assert.Equal(before["card-3"].Id, after["card-3"].Id); // its column was deleted, the card moved
        Assert.NotEqual(before["card-3"].ColumnId, after["card-3"].ColumnId);
        Assert.Equal(before["card-6"].UpdatedAt, after["card-6"].UpdatedAt); // untouched card, untouched row
        Assert.True(after["card-2"].UpdatedAt > before["card-2"].UpdatedAt);
    }

    [Fact]
    public async Task ConcurrentWrites_LeaveBothCopiesEqual()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        await Task.WhenAll(Enumerable.Range(0, 12).Select(async i =>
        {
            var board = await GetBoardAsync(client);
            board.Cards[$"card-x{i}"] = new ApiCard { Id = $"card-x{i}", Title = $"Card {i}", Details = "" };
            board.Columns[i % board.Columns.Count].CardIds.Insert(0, $"card-x{i}");
            await PutBoardAsync(client, board);
        }));

        await AssertTablesMatchJsonAsync(factory);
    }

    [Fact]
    public async Task BoardFromBeforeTheTables_IsFilledInByItsNextWrite()
    {
        using var factory = new CustomWebApplicationFactory();
        await using var db = OpenDb(factory);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(db.Database.GetMigrations().Single(m => m.EndsWith("_AddGuestUsers")));
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO tenants (name, created_at) VALUES ('old', now());
            INSERT INTO users (tenant_id, username, password_hash, created_at) SELECT id, 'old', {0}, now() FROM tenants;
            INSERT INTO boards (tenant_id, board_json, updated_at)
                SELECT id, '{{"columns":[{{"id":"col-a","title":"A","cardIds":["card-a"]}}],"cards":{{"card-a":{{"id":"card-a","title":"A","details":""}}}}}}', now() FROM tenants;
            """, PasswordHasher.Hash("old-password"));
        await migrator.MigrateAsync();

        // Backfilling is R2's job, so the tables start empty; the app still reads the JSON.
        Assert.Equal(0, await db.BoardColumns.IgnoreQueryFilters().CountAsync());
        var client = await factory.CreateClientForAsync("old", "old-password");
        await PutBoardAsync(client, await GetBoardAsync(client));

        await AssertTablesMatchJsonAsync(factory, boards: 2); // "old" and the seeded Development user
    }

    [Fact]
    public async Task NewTables_AreIsolatedPerTenant()
    {
        using var factory = new CustomWebApplicationFactory();
        await StartAsGuestAsync(factory);
        await using var all = OpenDb(factory);
        var users = await all.Users.IgnoreQueryFilters().OrderBy(u => u.Id).ToListAsync();
        var (mine, other) = (users[0], users[1]);
        foreach (var user in users)
        {
            var board = await all.Boards.IgnoreQueryFilters().SingleAsync(b => b.TenantId == user.TenantId);
            all.Add(new ChatSession
            {
                Board = board,
                User = user,
                Messages = [new() { Role = "user", Content = "Hi" }],
            });
        }
        await all.SaveChangesAsync();

        await using var db = OpenDb(factory, mine.TenantId);
        Assert.Equal(5, await db.BoardColumns.CountAsync());
        Assert.Equal(8, await db.Cards.CountAsync());
        Assert.Equal(1, await db.ChatSessions.CountAsync());
        Assert.Equal(1, await db.ChatMessages.CountAsync());

        // No tenant: the filters fail closed.
        Assert.Equal(0, await all.BoardColumns.CountAsync());
        Assert.Equal(0, await all.Cards.CountAsync());
        Assert.Equal(0, await all.ChatSessions.CountAsync());
        Assert.Equal(0, await all.ChatMessages.CountAsync());

        // Writing another tenant's row is refused by the app, and pointing at its user by the database.
        var foreign = await db.Cards.IgnoreQueryFilters().FirstAsync(c => c.TenantId == other.TenantId);
        foreign.Title = "Changed";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Cards.ExecuteUpdateAsync(s => s.SetProperty(c => c.AssigneeId, other.Id)));
        Assert.Equal("FK_cards_users_assignee", error.ConstraintName);
    }

    [Fact]
    public async Task DeletingAUser_OnlyUnassignsTheirCards_AndDeletingATenantRemovesEverything()
    {
        using var factory = new CustomWebApplicationFactory();
        _ = factory.CreateClient();
        await using var db = OpenDb(factory);
        var user = await db.Users.IgnoreQueryFilters().SingleAsync();
        await db.Cards.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(c => c.AssigneeId, user.Id));

        await db.Users.IgnoreQueryFilters().ExecuteDeleteAsync();

        Assert.Equal(8, await db.Cards.IgnoreQueryFilters().CountAsync(c => c.AssigneeId == null && c.TenantId == user.TenantId));

        await db.Tenants.ExecuteDeleteAsync();
        Assert.Equal(0, await db.Cards.IgnoreQueryFilters().CountAsync());
        Assert.Equal(0, await db.BoardColumns.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public void OrderKeys_SortOrdinally()
    {
        var keys = Enumerable.Range(0, 300).Select(OrderKey.At).ToList();

        Assert.Equal(["a0", "az", "b00", "b01", "b10"], [keys[0], keys[61], keys[62], keys[63], keys[124]]);
        Assert.Equal(keys.Order(StringComparer.Ordinal), keys);
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }
}
