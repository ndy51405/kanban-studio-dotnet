using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using KanbanStudio.Api.Auth;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;
using Microsoft.IdentityModel.JsonWebTokens;

namespace KanbanStudio.Tests;

/// <summary>Guests: flagged users with a tenant of their own, who can be saved as an account (docs/adr/0005).</summary>
public class GuestTests
{
    private sealed class EchoChatService : IAIChatService
    {
        public Task<AIChatResponse> ChatAsync(string message, List<ChatMessage> history, BoardData currentBoard, string locale, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AIChatResponse { Reply = "ok" });
    }

    private static readonly AIChatRequest Hello = new() { Message = "hi", History = [] };

    private static async Task<(HttpClient Client, LoginResponse Session)> StartGuestAsync(
        CustomWebApplicationFactory factory, string? locale = null)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/guest", new GuestRequest { Locale = locale });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var session = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        return (client, session);
    }

    private static bool HasGuestClaim(string token) =>
        new JsonWebTokenHandler().ReadJsonWebToken(token).TryGetClaim(JwtTokenService.GuestClaim, out var claim)
        && claim.Value == "true";

    private static Task<HttpResponseMessage> UpgradeAsync(HttpClient client, string username, string password = "s3cure-pass") =>
        client.PostAsJsonAsync("/api/auth/upgrade", new UpgradeRequest { Username = username, Password = password });

    [Fact]
    public async Task Guest_GetsAGeneratedName_AGuestToken_AndASampleBoardInTheLocale()
    {
        using var factory = new CustomWebApplicationFactory();

        var (client, session) = await StartGuestAsync(factory, "zh-TW");

        Assert.Matches("^guest-[a-z0-9]{8}$", session.Username);
        Assert.True(session.IsGuest);
        Assert.True(HasGuestClaim(session.Token));
        var board = await client.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Equal("待辦", board!.Columns[0].Title);
    }

    [Fact]
    public async Task Guest_WithoutABody_GetsTheEnglishSampleBoard()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/auth/guest", JsonContent.Create<GuestRequest?>(null));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.Token);
        var board = await client.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Equal("Backlog", board!.Columns[0].Title);
    }

    [Fact]
    public async Task RegisteredUsers_GetNoGuestClaim()
    {
        using var factory = new CustomWebApplicationFactory();

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = "user", Password = "password" });

        var session = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.False(session!.IsGuest);
        Assert.False(HasGuestClaim(session.Token));
    }

    [Fact]
    public async Task Guests_AreIsolatedFromEachOther()
    {
        using var factory = new CustomWebApplicationFactory();
        var (first, firstSession) = await StartGuestAsync(factory);
        var (second, secondSession) = await StartGuestAsync(factory);
        Assert.NotEqual(firstSession.Username, secondSession.Username);

        var board = (await first.GetFromJsonAsync<BoardData>("/api/kanban"))!;
        board.Columns[0].Title = "Only mine";
        (await first.PutAsJsonAsync("/api/kanban", board)).EnsureSuccessStatusCode();

        var other = await second.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Equal("Backlog", other!.Columns[0].Title);
    }

    [Theory]
    [InlineData("")]
    [InlineData("anything")]
    public async Task Login_AsAGuest_IsRefused(string password)
    {
        using var factory = new CustomWebApplicationFactory();
        var (_, session) = await StartGuestAsync(factory);

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = session.Username, Password = password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Upgrade_KeepsTheBoard_AndSignsInAsARegisteredUser()
    {
        using var factory = new CustomWebApplicationFactory();
        var (client, _) = await StartGuestAsync(factory);
        var board = (await client.GetFromJsonAsync<BoardData>("/api/kanban"))!;
        board.Columns[0].Title = "Kept";
        (await client.PutAsJsonAsync("/api/kanban", board)).EnsureSuccessStatusCode();

        var response = await UpgradeAsync(client, "keeper");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var upgraded = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.Equal("keeper", upgraded.Username);
        Assert.False(upgraded.IsGuest);
        Assert.False(HasGuestClaim(upgraded.Token));

        var signedIn = await factory.CreateClientForAsync("keeper", "s3cure-pass");
        var kept = await signedIn.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Equal("Kept", kept!.Columns[0].Title);
    }

    [Fact]
    public async Task Upgrade_ToATakenName_Returns409()
    {
        using var factory = new CustomWebApplicationFactory();
        var (client, _) = await StartGuestAsync(factory);

        var response = await UpgradeAsync(client, "user");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("ab", "s3cure-pass")]
    [InlineData("has space", "s3cure-pass")]
    [InlineData("keeper", "short")]
    public async Task Upgrade_WithInvalidCredentials_Returns422(string username, string password)
    {
        using var factory = new CustomWebApplicationFactory();
        var (client, _) = await StartGuestAsync(factory);

        var response = await UpgradeAsync(client, username, password);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Upgrade_ByARegisteredUser_Returns403()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await UpgradeAsync(client, "renamed");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Upgrade_Twice_WithTheOldGuestToken_Returns403()
    {
        using var factory = new CustomWebApplicationFactory();
        var (client, _) = await StartGuestAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await UpgradeAsync(client, "first-name")).StatusCode);

        var again = await UpgradeAsync(client, "second-name");

        Assert.Equal(HttpStatusCode.Forbidden, again.StatusCode);
    }

    [Fact]
    public async Task Upgrade_WithoutAToken_Returns401()
    {
        using var factory = new CustomWebApplicationFactory();

        var response = await UpgradeAsync(factory.CreateClient(), "keeper");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Register_WithAGuestLookingName_IsAnOrdinaryAccount()
    {
        // Being a Guest is the flag, never the name (docs/adr/0005).
        using var factory = new CustomWebApplicationFactory();

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Username = "guest-abcd1234", Password = "s3cure-pass" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.False(session!.IsGuest);
        Assert.False(HasGuestClaim(session.Token));
        await factory.CreateClientForAsync("guest-abcd1234", "s3cure-pass");
    }

    [Fact]
    public async Task Guest_OverTheDailyPerIpLimit_Returns429()
    {
        using var factory = new CustomWebApplicationFactory { GuestsPerIpPerDay = 2 };
        await StartGuestAsync(factory);
        await StartGuestAsync(factory);

        var third = await factory.CreateClient().PostAsJsonAsync("/api/auth/guest", new GuestRequest());

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        // Signing in and registering are not counted against the guest allowance.
        await factory.CreateAuthenticatedClientAsync();
    }

    [Fact]
    public async Task Guest_GetsTheGuestAiQuota_UntilUpgraded()
    {
        using var factory = new CustomWebApplicationFactory
        {
            AiDailyPerTenant = 5,
            AiDailyPerGuestTenant = 1,
            MockChatService = new EchoChatService(),
        };
        var (client, _) = await StartGuestAsync(factory);

        Assert.Equal(1, (await client.GetFromJsonAsync<ChatUsage>("/api/chat/usage"))!.DailyLimit);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/chat", Hello)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/chat", Hello)).StatusCode);

        var upgraded = (await (await UpgradeAsync(client, "keeper")).Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", upgraded.Token);

        var usage = (await client.GetFromJsonAsync<ChatUsage>("/api/chat/usage"))!;
        Assert.Equal(5, usage.DailyLimit);
        Assert.Equal(4, usage.RemainingToday);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/chat", Hello)).StatusCode);
    }
}
