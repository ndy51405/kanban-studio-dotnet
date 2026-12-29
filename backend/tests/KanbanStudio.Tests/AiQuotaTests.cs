using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KanbanStudio.Tests;

public class AiQuotaTests
{
    private sealed class CountingChatService : IAIChatService
    {
        public int Calls;

        public Task<AIChatResponse> ChatAsync(string message, List<ChatMessage> history, BoardData currentBoard, string locale, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(new AIChatResponse { Reply = "ok" });
        }
    }

    /// <summary>Fails every request with the given error, after running <paramref name="onCall"/>.</summary>
    private sealed class FailingChatService(Exception error, Action? onCall = null) : IAIChatService
    {
        public Task<AIChatResponse> ChatAsync(string message, List<ChatMessage> history, BoardData currentBoard, string locale, CancellationToken cancellationToken = default)
        {
            onCall?.Invoke();
            throw error;
        }
    }

    private static readonly AiBusyException Busy = new("busy", new HttpRequestException("503"));

    private sealed class SettableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>
    /// The standard factory with the quota service on a clock the test controls. Only the quota service gets it:
    /// JWTs are issued and checked against the real clock, so a fake date cannot make them invalid.
    /// </summary>
    private sealed class ClockFactory(SettableTimeProvider clock) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => services.AddScoped<IAiUsageService>(
                sp => ActivatorUtilities.CreateInstance<AiUsageService>(sp, clock)));
        }
    }

    private static readonly AIChatRequest Hello = new() { Message = "hi", History = [] };

    private static async Task<HttpClient> RegisterAsync(CustomWebApplicationFactory factory, string username)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest { Username = username, Password = "s3cure-pass" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await factory.CreateClientForAsync(username, "s3cure-pass");
    }

    [Fact]
    public async Task Chat_CountsEachRequest_AndRejectsOverTheTenantLimit()
    {
        var ai = new CountingChatService();
        using var factory = new CustomWebApplicationFactory { AiDailyPerTenant = 3, MockChatService = ai };
        var client = await factory.CreateAuthenticatedClientAsync();

        for (var i = 1; i <= 3; i++)
        {
            var response = await client.PostAsJsonAsync("/api/chat", Hello);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var usage = (await response.Content.ReadFromJsonAsync<AIChatResponse>())!.Usage!;
            Assert.Equal(i, usage.UsedToday);
            Assert.Equal(3 - i, usage.RemainingToday);
            Assert.Equal(3, usage.DailyLimit);
        }

        var rejected = await client.PostAsJsonAsync("/api/chat", Hello);

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        var body = await rejected.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("You've used all 3 AI requests for today", body.GetProperty("detail").GetString());
        Assert.Equal(3, body.GetProperty("usage").GetProperty("usedToday").GetInt32());
        Assert.Equal(0, body.GetProperty("usage").GetProperty("remainingToday").GetInt32());
        Assert.Equal(3, ai.Calls);
    }

    [Fact]
    public async Task Usage_ReflectsRequestsAndConfiguredLimits()
    {
        using var factory = new CustomWebApplicationFactory { AiDailyPerTenant = 5, MockChatService = new CountingChatService() };
        var client = await factory.CreateAuthenticatedClientAsync();

        var before = await client.GetFromJsonAsync<ChatUsage>("/api/chat/usage");
        await client.PostAsJsonAsync("/api/chat", Hello);
        await client.PostAsJsonAsync("/api/chat", Hello);
        var after = await client.GetFromJsonAsync<ChatUsage>("/api/chat/usage");

        Assert.Equal(0, before!.UsedToday);
        Assert.Equal(5, before.RemainingToday);
        Assert.Equal(2, after!.UsedToday);
        Assert.Equal(3, after.RemainingToday);
        Assert.Equal(5, after.DailyLimit);
        Assert.Equal(2000, after.MessageMaxChars);
        Assert.Equal(20, after.HistoryMaxMessages);
        Assert.Equal(10000, after.HistoryMaxTotalChars);
        Assert.Equal(TimeSpan.Zero, after.ResetsAt.Offset);
        Assert.Equal(TimeSpan.Zero, after.ResetsAt.TimeOfDay);
        Assert.Equal(DateTime.UtcNow.Date.AddDays(1), after.ResetsAt.UtcDateTime.Date);
    }

    [Fact]
    public async Task Quota_IsPerTenant()
    {
        using var factory = new CustomWebApplicationFactory { AiDailyPerTenant = 1, MockChatService = new CountingChatService() };
        var first = await factory.CreateAuthenticatedClientAsync();
        var second = await RegisterAsync(factory, "second-user");

        Assert.Equal(HttpStatusCode.OK, (await first.PostAsJsonAsync("/api/chat", Hello)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await first.PostAsJsonAsync("/api/chat", Hello)).StatusCode);

        var secondUsage = await second.GetFromJsonAsync<ChatUsage>("/api/chat/usage");
        Assert.Equal(0, secondUsage!.UsedToday);
        Assert.Equal(HttpStatusCode.OK, (await second.PostAsJsonAsync("/api/chat", Hello)).StatusCode);
    }

    [Fact]
    public async Task GlobalLimit_AppliesAcrossTenants()
    {
        var ai = new CountingChatService();
        using var factory = new CustomWebApplicationFactory { AiDailyGlobal = 2, MockChatService = ai };
        var first = await factory.CreateAuthenticatedClientAsync();
        var second = await RegisterAsync(factory, "second-user");

        Assert.Equal(HttpStatusCode.OK, (await first.PostAsJsonAsync("/api/chat", Hello)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.PostAsJsonAsync("/api/chat", Hello)).StatusCode);

        foreach (var client in new[] { first, second })
        {
            var rejected = await client.PostAsJsonAsync("/api/chat", Hello);
            Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
            var body = await rejected.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Contains("daily limit for the whole site", body.GetProperty("detail").GetString());
            Assert.Equal(1, body.GetProperty("usage").GetProperty("usedToday").GetInt32());
        }
        Assert.Equal(2, ai.Calls);
    }

    [Fact]
    public async Task InvalidRequests_DoNotUseQuota()
    {
        var ai = new CountingChatService();
        using var factory = new CustomWebApplicationFactory { AiDailyPerTenant = 1, MockChatService = ai };
        var client = await factory.CreateAuthenticatedClientAsync();

        var empty = await client.PostAsJsonAsync("/api/chat", new AIChatRequest { Message = "  ", History = [] });
        var tooLong = await client.PostAsJsonAsync("/api/chat", new AIChatRequest { Message = new string('a', 2001), History = [] });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, empty.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooLong.StatusCode);
        Assert.Equal(0, (await client.GetFromJsonAsync<ChatUsage>("/api/chat/usage"))!.UsedToday);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/chat", Hello)).StatusCode);
        Assert.Equal(1, ai.Calls);
    }

    [Fact]
    public async Task BusyAi_DoesNotUseQuota()
    {
        using var factory = new CustomWebApplicationFactory { AiDailyPerTenant = 1, MockChatService = new FailingChatService(Busy) };
        var client = await factory.CreateAuthenticatedClientAsync();

        // With a limit of 1, the second request is only let through because the first was given back.
        for (var i = 0; i < 2; i++)
        {
            var response = await client.PostAsJsonAsync("/api/chat", Hello);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var usage = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("usage");
            Assert.Equal(0, usage.GetProperty("usedToday").GetInt32());
            Assert.Equal(1, usage.GetProperty("remainingToday").GetInt32());
        }
    }

    [Fact]
    public async Task OtherAiFailures_StillUseQuota()
    {
        using var factory = new CustomWebApplicationFactory { MockChatService = new FailingChatService(new InvalidOperationException("bad reply")) };
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/chat", Hello);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(1, (await client.GetFromJsonAsync<ChatUsage>("/api/chat/usage"))!.UsedToday);
    }

    [Fact]
    public async Task Refund_GoesToTheDayTheRequestWasCounted()
    {
        var beforeMidnight = new DateTimeOffset(2026, 3, 10, 23, 59, 50, TimeSpan.Zero);
        var clock = new SettableTimeProvider(beforeMidnight);
        var ai = new FailingChatService(Busy, onCall: () => clock.Now = beforeMidnight.AddSeconds(30));
        using var factory = new ClockFactory(clock) { MockChatService = ai };
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/chat", Hello);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(0, (await client.GetFromJsonAsync<ChatUsage>("/api/chat/usage"))!.UsedToday);
        clock.Now = beforeMidnight;
        Assert.Equal(0, (await client.GetFromJsonAsync<ChatUsage>("/api/chat/usage"))!.UsedToday);
    }

    [Fact]
    public async Task Quota_StartsOverOnTheNextUtcDay()
    {
        var clock = new SettableTimeProvider(new DateTimeOffset(2026, 3, 10, 23, 59, 0, TimeSpan.Zero));
        using var factory = new ClockFactory(clock) { AiDailyPerTenant = 1, MockChatService = new CountingChatService() };
        var client = await factory.CreateAuthenticatedClientAsync();

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/chat", Hello)).StatusCode);
        var rejected = await client.PostAsJsonAsync("/api/chat", Hello);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        var detail = (await rejected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
        Assert.Contains("2026-03-11 00:00 UTC", detail);

        clock.Now = clock.Now.AddMinutes(2);

        var usage = await client.GetFromJsonAsync<ChatUsage>("/api/chat/usage");
        Assert.Equal(0, usage!.UsedToday);
        Assert.Equal(new DateTimeOffset(2026, 3, 12, 0, 0, 0, TimeSpan.Zero), usage.ResetsAt);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/chat", Hello)).StatusCode);
    }
}
