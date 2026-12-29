using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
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
/// How whole boards are stored in the board_columns and cards tables, and the migrations that moved them there from
/// board_json (docs/DB_MIGRATION_PLAN.md, section 6).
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
    /// Right after the backfill: rebuilds every board from the tables and compares it with board_json, using the same
    /// query the BackfillBoardTables migration uses to decide whether it may go on.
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

    private static async Task AssertBoardIsAsync(HttpClient client, BoardData expected) =>
        Assert.Equal(Text(expected), Text(await GetBoardAsync(client)));

    /// <summary>The whole board as text, to compare; the order of the cards dictionary does not matter.</summary>
    private static string Text(BoardData board) => JsonSerializer.Serialize(new
    {
        board.Columns,
        Cards = board.Cards.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => c.Value),
    });

    private static async Task<BoardData> GetBoardAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<BoardData>("/api/kanban"))!;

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
        await AssertBoardIsAsync(await factory.CreateAuthenticatedClientAsync(), BoardSeed.Create("en")); // the seeded Development user

        var guest = await StartAsGuestAsync(factory);
        await AssertBoardIsAsync(guest, BoardSeed.Create("zh-TW"));

        // Registering while signed in to another tenant: the new rows belong to the new tenant, not the caller's.
        var register = await guest.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Username = "alice", Password = "alice-password-123" });
        Assert.True(register.IsSuccessStatusCode, $"register returned {register.StatusCode}");
        await AssertBoardIsAsync(await factory.CreateClientForAsync("alice", "alice-password-123"), BoardSeed.Create("en"));

        await using var db = OpenDb(factory);
        var perTenant = await db.Cards.IgnoreQueryFilters().GroupBy(c => c.TenantId).Select(g => g.Count()).ToListAsync();
        Assert.Equal([8, 8, 8], perTenant);
    }

    [Fact]
    public async Task WholeBoardWrite_WritesTheTables()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        var rearranged = Rearrange(await GetBoardAsync(client));
        await factory.ReplaceBoardAsync(client, rearranged);
        await AssertBoardIsAsync(client, rearranged);

        var empty = await GetBoardAsync(client);
        empty.Cards.Clear();
        empty.Columns.ForEach(c => c.CardIds.Clear());
        await factory.ReplaceBoardAsync(client, empty);
        await AssertBoardIsAsync(client, empty);
    }

    [Fact]
    public async Task AiChange_Undo_AndReset_WriteTheTables()
    {
        using var factory = new CustomWebApplicationFactory { MockChatService = new FakeChatService(Rearrange) };
        var client = await factory.CreateAuthenticatedClientAsync();
        // Changed first, so that undo must bring back this board and not the one from sign-up.
        var original = await GetBoardAsync(client);
        original.Cards["card-1"].Title = "Changed before the AI";
        await factory.ReplaceBoardAsync(client, original);

        (await client.PostAsJsonAsync("/api/chat", new AIChatRequest { Message = "Rearrange" })).EnsureSuccessStatusCode();
        await AssertBoardIsAsync(client, Rearrange(JsonSerializer.Deserialize<BoardData>(JsonSerializer.Serialize(original))!));

        var undo = await client.PostAsync("/api/kanban/undo-ai", null);
        undo.EnsureSuccessStatusCode();
        await AssertBoardIsAsync(client, original);
        Assert.Equal(Text(original), Text((await undo.Content.ReadFromJsonAsync<BoardData>())!));
        Assert.DoesNotContain("cardExtras", await undo.Content.ReadAsStringAsync());

        await factory.ReplaceBoardAsync(client, Rearrange(await GetBoardAsync(client)));
        (await client.PostAsJsonAsync("/api/kanban/reset", new ResetBoardRequest { Locale = "zh-TW" })).EnsureSuccessStatusCode();
        await AssertBoardIsAsync(client, BoardSeed.Create("zh-TW"));
    }

    [Fact]
    public async Task UndoOfAnAiChange_BringsBackWhatTheAiDoesNotSee()
    {
        // Rearrange deletes card-1 and the column col-discovery.
        using var factory = new CustomWebApplicationFactory { MockChatService = new FakeChatService(Rearrange) };
        var client = await factory.CreateAuthenticatedClientAsync();
        await using var db = OpenDb(factory);
        var userId = await db.Users.IgnoreQueryFilters().Select(u => u.Id).SingleAsync();
        await db.Cards.IgnoreQueryFilters().Where(c => c.PublicId == "card-1").ExecuteUpdateAsync(s => s
            .SetProperty(c => c.Priority, (short)3)
            .SetProperty(c => c.AssigneeId, userId)
            .SetProperty(c => c.DueDate, new DateOnly(2027, 1, 31)));
        await db.BoardColumns.IgnoreQueryFilters().Where(c => c.PublicId == "col-discovery")
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.WipLimit, 4));

        (await client.PostAsJsonAsync("/api/chat", new AIChatRequest { Message = "Rearrange" })).EnsureSuccessStatusCode();
        Assert.False(await db.Cards.IgnoreQueryFilters().AnyAsync(c => c.PublicId == "card-1"));
        (await client.PostAsync("/api/kanban/undo-ai", null)).EnsureSuccessStatusCode();

        var card = await db.Cards.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.PublicId == "card-1");
        Assert.Equal(((short?)3, (long?)userId, (DateOnly?)new DateOnly(2027, 1, 31)), (card.Priority, card.AssigneeId, card.DueDate));
        Assert.Equal(4, (await db.BoardColumns.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.PublicId == "col-discovery")).WipLimit);
    }

    [Fact]
    public async Task Undo_ReadsASnapshotTakenByR2()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();
        await using var db = OpenDb(factory);
        var old = BoardSeed.Create("zh-TW");
        await db.Boards.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(b => b.PreviousBoardJson, JsonSerializer.Serialize(old)));

        (await client.PostAsync("/api/kanban/undo-ai", null)).EnsureSuccessStatusCode();

        await AssertBoardIsAsync(client, old);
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

        var board = await GetBoardAsync(client);
        Assert.Equal("", board.Cards["card-1"].Details);
        Assert.Empty(board.Columns.Single(c => c.Id == "col-new").CardIds);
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

        await factory.ReplaceBoardAsync(client, Rearrange(await GetBoardAsync(client)));

        var after = await db.Cards.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(c => c.PublicId);
        Assert.Equal(before["card-4"].Id, after["card-4"].Id);
        Assert.Equal((short)2, after["card-4"].Priority);
        Assert.Equal(before["card-3"].Id, after["card-3"].Id); // its column was deleted, the card moved
        Assert.NotEqual(before["card-3"].ColumnId, after["card-3"].ColumnId);
        Assert.Equal(before["card-6"].UpdatedAt, after["card-6"].UpdatedAt); // untouched card, untouched row
        Assert.True(after["card-2"].UpdatedAt > before["card-2"].UpdatedAt);
    }

    [Fact]
    public async Task ConcurrentWrites_DoNotMix()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        var sent = await Task.WhenAll(Enumerable.Range(0, 12).Select(async i =>
        {
            var board = await GetBoardAsync(client);
            board.Cards[$"card-x{i}"] = new ApiCard { Id = $"card-x{i}", Title = $"Card {i}", Details = "" };
            board.Columns[i % board.Columns.Count].CardIds.Insert(0, $"card-x{i}");
            await factory.ReplaceBoardAsync(client, board);
            return Text(board);
        }));

        Assert.Contains(Text(await GetBoardAsync(client)), sent);
    }

    [Fact]
    public async Task DropBoardJson_KeepsTheBoards_AndCanBeUndone()
    {
        using var factory = new CustomWebApplicationFactory();
        await using var db = OpenDb(factory);
        var migrator = db.GetService<IMigrator>();
        var r3 = db.Database.GetMigrations().Single(m => m.EndsWith("_MakeBoardJsonNullable"));
        await migrator.MigrateAsync(r3);
        TenantProvisioning.AddTenantWithOwner(db, "user", PasswordHasher.Hash("password"), "zh-TW"); // works on R3's schema
        await db.SaveChangesAsync();
        Assert.Equal((1, true), await SchemaAsync());

        await migrator.MigrateAsync();

        Assert.Equal((0, false), await SchemaAsync());
        await AssertBoardIsAsync(await factory.CreateAuthenticatedClientAsync(), BoardSeed.Create("zh-TW"));

        await migrator.MigrateAsync(r3);

        Assert.Equal((1, true), await SchemaAsync());
        // R2 cannot load a board whose board_json is null.
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("""SELECT count(*)::int AS "Value" FROM boards WHERE board_json IS NULL""").SingleAsync());

        async Task<(int JsonColumns, bool OneBoardPerTenant)> SchemaAsync() => (
            await db.Database.SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value" FROM information_schema.columns
                WHERE table_name = 'boards' AND column_name = 'board_json'
                """).SingleAsync(),
            await db.Database.SqlQueryRaw<bool>("""
                SELECT indisunique AS "Value" FROM pg_index WHERE indexrelid = '"IX_boards_tenant_id"'::regclass
                """).SingleAsync());
    }

    [Fact]
    public async Task Get_KeepsTheOrder_OfAFullColumn_AndEmptyColumns()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();
        // Past 62 cards the sort keys get longer; the ids are in the opposite order, so only the keys can sort them.
        var ids = Enumerable.Range(0, 200).Select(i => $"card-{999 - i}").ToList();
        await factory.ReplaceBoardAsync(client, new BoardData
        {
            Columns = [new() { Id = "z", Title = "Empty" }, new() { Id = "a", Title = "Full", CardIds = ids }],
            Cards = ids.ToDictionary(id => id, id => new ApiCard { Id = id, Title = id, Details = $"About {id}" }),
        });

        var board = await GetBoardAsync(client);

        Assert.Equal(["z", "a"], board.Columns.Select(c => c.Id));
        Assert.Empty(board.Columns[0].CardIds);
        Assert.Equal(ids, board.Columns[1].CardIds);
        Assert.Equal(200, board.Cards.Count);
        Assert.Equal("About card-999", board.Cards["card-999"].Details);
    }

    [Fact]
    public async Task Get_DuringWrites_NeverSeesAHalfWrittenBoard()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();
        var original = await GetBoardAsync(client);
        var changed = Rearrange(await GetBoardAsync(client));
        static string Shape(BoardData b) =>
            string.Join("|", b.Columns.Select(c => $"{c.Id}:{string.Join(",", c.CardIds)}")) + "#" + b.Cards.Count;
        string[] expected = [Shape(original), Shape(changed)];

        var writes = Task.Run(async () =>
        {
            for (var i = 0; i < 30; i++)
            {
                await factory.ReplaceBoardAsync(client, i % 2 == 0 ? changed : original);
            }
        });
        do
        {
            Assert.Contains(Shape(await GetBoardAsync(client)), expected);
        } while (!writes.IsCompleted);
        await writes;
    }

    /// <summary>Applies the backfill and stops there: a later migration drops the board_json it is compared with.</summary>
    private static Task BackfillAsync(KanbanDbContext db, IMigrator migrator) =>
        migrator.MigrateAsync(db.Database.GetMigrations().Single(m => m.EndsWith("_BackfillBoardTables")));

    /// <summary>Migrates to R1's schema and adds one board per document, each with its own tenant.</summary>
    private static async Task<IMigrator> StartFromR1Async(KanbanDbContext db, params string[] boards)
    {
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(db.Database.GetMigrations().Single(m => m.EndsWith("_AddBoardTables")));
        foreach (var json in boards)
        {
            await db.Database.ExecuteSqlRawAsync("""
                WITH t AS (INSERT INTO tenants (name, created_at) VALUES ('old', now()) RETURNING id)
                INSERT INTO boards (tenant_id, board_json, updated_at) SELECT id, {0}::jsonb, now() FROM t;
                """, json);
        }
        return migrator;
    }

    [Fact]
    public async Task Backfill_FillsTheTablesFromTheJson()
    {
        using var factory = new CustomWebApplicationFactory();
        await using var db = OpenDb(factory);
        var ids = Enumerable.Range(0, 150).Select(i => $"card-{999 - i}").ToList();
        var full = JsonSerializer.Serialize(new BoardData
        {
            Columns = [new() { Id = "z", Title = "Empty" }, new() { Id = "a", Title = "Full", CardIds = ids }],
            Cards = ids.ToDictionary(id => id, id => new ApiCard { Id = id, Title = id, Details = "" }),
        });
        var migrator = await StartFromR1Async(db, full, JsonSerializer.Serialize(BoardSeed.Create("zh-TW")), """{"columns":[],"cards":{}}""");
        // A board that R1 already wrote has rows, which here no longer match its JSON.
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO board_columns (tenant_id, board_id, public_id, title, position, created_at, updated_at)
                SELECT tenant_id, id, 'stale', 'Stale', 'a0', now(), now() FROM boards;
            """);

        await BackfillAsync(db, migrator);

        await AssertTablesMatchJsonAsync(factory, boards: 3);
        // The keys must be the ones the app makes, or its next write would touch every row.
        var keys = await db.Cards.IgnoreQueryFilters().Where(c => c.Column.PublicId == "a")
            .ToDictionaryAsync(c => c.PublicId, c => c.Position);
        Assert.Equal(ids.Select((_, i) => OrderKey.At(i)), ids.Select(id => keys[id]));
    }

    [Theory]
    [InlineData("""{"columns":[],"cards":{"card-a":{"id":"card-a","title":"A","details":""}}}""")] // in no column
    [InlineData("""{"columns":[{"id":"c","title":"C","cardIds":["gone"]}],"cards":{}}""")] // no such card
    public async Task Backfill_OfABoardItCannotCopyExactly_RollsBack(string broken)
    {
        using var factory = new CustomWebApplicationFactory();
        await using var db = OpenDb(factory);
        var migrator = await StartFromR1Async(db, JsonSerializer.Serialize(BoardSeed.Create("en")), broken);

        await Assert.ThrowsAsync<PostgresException>(() => BackfillAsync(db, migrator));

        Assert.EndsWith("_AddBoardTables", (await db.Database.GetAppliedMigrationsAsync()).Last());
        Assert.Equal(0, await db.BoardColumns.IgnoreQueryFilters().CountAsync());
        Assert.Equal(2, await db.Boards.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task Backfill_WaitsForAWriteInProgress_AndIncludesIt()
    {
        using var factory = new CustomWebApplicationFactory();
        await using var db = OpenDb(factory);
        var migrator = await StartFromR1Async(db, """{"columns":[],"cards":{}}""");

        await using var writer = OpenDb(factory);
        await using var transaction = await writer.Database.BeginTransactionAsync();
        await writer.Database.ExecuteSqlRawAsync("""
            UPDATE boards SET board_json = '{{"columns":[{{"id":"late","title":"Late","cardIds":[]}}],"cards":{{}}}}'
            """);
        var migration = BackfillAsync(db, migrator);
        Assert.NotSame(migration, await Task.WhenAny(migration, Task.Delay(1000)));
        await transaction.CommitAsync();
        await migration;

        await AssertTablesMatchJsonAsync(factory);
        Assert.Equal("late", (await db.BoardColumns.IgnoreQueryFilters().SingleAsync()).PublicId);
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
