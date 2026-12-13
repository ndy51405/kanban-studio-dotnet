using System.Net;
using System.Net.Http.Json;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;

namespace KanbanStudio.Tests;

public class RateLimitTests
{
    private sealed class EchoChatService : IAIChatService
    {
        public Task<AIChatResponse> ChatAsync(string message, List<ChatMessage> history, BoardData currentBoard, CancellationToken cancellationToken = default) =>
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
}
