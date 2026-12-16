using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Models;
using Microsoft.Extensions.DependencyInjection;

namespace KanbanStudio.Tests;

/// <summary>Theme and Locale kept with the user (docs/adr/0003) and the Sample Board's Locale (docs/adr/0004).</summary>
public class PreferencesTests
{
    private static async Task<LoginResponse> LoginAsync(HttpClient client, string username, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Username = username, Password = password });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    [Fact]
    public async Task Login_BeforeAnyChoice_ReturnsEmptyPreferences()
    {
        using var factory = new CustomWebApplicationFactory();

        var session = await LoginAsync(factory.CreateClient(), "user", "password");

        Assert.Null(session.Preferences.Theme);
        Assert.Null(session.Preferences.Locale);
    }

    [Fact]
    public async Task PutPreferences_IsReturnedByTheNextLogin()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PutAsJsonAsync("/api/me/preferences", new Preferences { Theme = "forest", Locale = "zh-TW" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await response.Content.ReadFromJsonAsync<Preferences>();
        Assert.Equal("forest", saved!.Theme);
        Assert.Equal("zh-TW", saved.Locale);

        var session = await LoginAsync(factory.CreateClient(), "user", "password");
        Assert.Equal("forest", session.Preferences.Theme);
        Assert.Equal("zh-TW", session.Preferences.Locale);
    }

    [Fact]
    public async Task PutPreferences_WithNulls_ClearsTheChoices()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();
        (await client.PutAsJsonAsync("/api/me/preferences", new Preferences { Theme = "space", Locale = "en" })).EnsureSuccessStatusCode();

        (await client.PutAsJsonAsync("/api/me/preferences", new Preferences())).EnsureSuccessStatusCode();

        var session = await LoginAsync(factory.CreateClient(), "user", "password");
        Assert.Null(session.Preferences.Theme);
        Assert.Null(session.Preferences.Locale);
    }

    [Theory]
    [InlineData("Forest", null)]
    [InlineData("a", null)]
    [InlineData("no spaces", null)]
    [InlineData("1theme", null)]
    [InlineData(null, "fr")]
    [InlineData(null, "zh-tw")]
    public async Task PutPreferences_InvalidValue_Returns422(string? theme, string? locale)
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PutAsJsonAsync("/api/me/preferences", new Preferences { Theme = theme, Locale = locale });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task PutPreferences_AcceptsAThemeTheServerHasNeverHeardOf()
    {
        // The Theme list lives in the frontend; adding a Theme must not need a backend change (docs/adr/0001).
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PutAsJsonAsync("/api/me/preferences", new Preferences { Theme = "deep-sea-2" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PutPreferences_WithoutToken_Returns401()
    {
        using var factory = new CustomWebApplicationFactory();

        var response = await factory.CreateClient().PutAsJsonAsync("/api/me/preferences", new Preferences { Theme = "space" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PutPreferences_ChangesOnlyTheSignedInUser()
    {
        using var factory = new CustomWebApplicationFactory();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KanbanDbContext>();
            TenantProvisioning.AddTenantWithOwner(db, "alice", PasswordHasher.Hash("alice-password"));
            await db.SaveChangesAsync();
        }
        var client = await factory.CreateAuthenticatedClientAsync();

        (await client.PutAsJsonAsync("/api/me/preferences", new Preferences { Theme = "origami" })).EnsureSuccessStatusCode();

        var alice = await LoginAsync(factory.CreateClient(), "alice", "alice-password");
        Assert.Null(alice.Preferences.Theme);
    }

    [Fact]
    public async Task Register_InChinese_GetsTheChineseSampleBoard()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Username = "taipei", Password = "s3cure-pass", Locale = "zh-TW" });

        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.Token);
        var board = await client.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Equal("待辦", board!.Columns[0].Title);
        Assert.Equal("對齊路線圖主題", board.Cards["card-1"].Title);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("fr")]
    public async Task Register_WithoutAKnownLocale_GetsTheEnglishSampleBoard(string? locale)
    {
        using var factory = new CustomWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Username = "london", Password = "s3cure-pass", Locale = locale });

        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.Token);
        var board = await client.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Equal("Backlog", board!.Columns[0].Title);
    }

    [Fact]
    public async Task Reset_InChinese_RestoresTheChineseSampleBoard()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/kanban/reset", new ResetBoardRequest { Locale = "zh-TW" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = await client.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Equal("待辦", stored!.Columns[0].Title);
        Assert.Equal(8, stored.Cards.Count);
    }

    [Fact]
    public void SampleBoard_HasTheSameShapeInEveryLocale()
    {
        var english = BoardSeed.Create("en");
        var chinese = BoardSeed.Create("zh-TW");

        Assert.Equal(english.Columns.Select(c => c.Id), chinese.Columns.Select(c => c.Id));
        Assert.Equal(english.Columns.Select(c => c.CardIds), chinese.Columns.Select(c => c.CardIds));
        Assert.Equal(english.Cards.Keys.Order(), chinese.Cards.Keys.Order());
        Assert.NotEqual(english.Cards["card-1"].Title, chinese.Cards["card-1"].Title);
    }
}
