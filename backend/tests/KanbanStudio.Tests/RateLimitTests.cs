using System.Net;
using System.Net.Http.Json;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;

namespace KanbanStudio.Tests;

public class RateLimitTests
{
    private sealed class EchoChatService : IAIChatService
    {
        public Task<AIChatResponse> ChatAsync(string message, List<ChatMessage> history, BoardData currentBoard, string locale, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AIChatResponse { Reply = "ok" });
    }

    [Fact]
    public async Task Login_OverTheLimit_Returns429()
    {
        using var factory = new CustomWebApplicationFactory { AuthPerMinute = 2 };
        var client = factory.CreateClient();
        var payload = new LoginRequest { Username = "user", Password = "wrong-password" };

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", payload)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", payload)).StatusCode);
        var third = await client.PostAsJsonAsync("/api/auth/login", payload);

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    [Fact]
    public async Task Chat_OverTheLimit_Returns429()
    {
        using var factory = new CustomWebApplicationFactory { ChatPerMinute = 1, MockChatService = new EchoChatService() };
        var client = await factory.CreateAuthenticatedClientAsync();
        var payload = new AIChatRequest { Message = "hi", History = [] };

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/chat", payload)).StatusCode);
        var second = await client.PostAsJsonAsync("/api/chat", payload);

        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
    }

    [Fact]
    public async Task Chat_OverThePerIpLimit_Returns429EvenAcrossAccounts()
    {
        using var factory = new CustomWebApplicationFactory { ChatPerIpPerMinute = 2, MockChatService = new EchoChatService() };
        var first = await factory.CreateAuthenticatedClientAsync();
        var register = await factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Username = "second-user", Password = "s3cure-pass" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var second = await factory.CreateClientForAsync("second-user", "s3cure-pass");
        var payload = new AIChatRequest { Message = "hi", History = [] };

        Assert.Equal(HttpStatusCode.OK, (await first.PostAsJsonAsync("/api/chat", payload)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.PostAsJsonAsync("/api/chat", payload)).StatusCode);
        var third = await second.PostAsJsonAsync("/api/chat", payload);

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        var body = await third.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal("Too many requests. Please wait a minute and try again.", body.GetProperty("detail").GetString());
        // Other endpoints are not counted against the per-IP chat limit.
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/api/chat/usage")).StatusCode);
    }
}
