using System.Net;
using System.Text;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Limits;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace KanbanStudio.Tests;

/// <summary>Test classes that change the GEMINI_* environment variables share this collection, so they never overlap.</summary>
internal static class GeminiEnvironment
{
    public const string Collection = "Gemini environment variables";
}

/// <summary>
/// The app's real Gemini HttpClient setup against a fake Gemini, on a fake clock: no request leaves the machine and
/// no test waits for a real backoff or timeout.
/// </summary>
[Collection(GeminiEnvironment.Collection)]
public sealed class GeminiResilienceTests : IDisposable
{
    private const string Primary = "test-model";
    private const string Fallback = GeminiChatService.FallbackModel;
    private const string OkBody = """{"candidates":[{"content":{"parts":[{"text":"{\"reply\":\"Hi\"}"}]},"finishReason":"STOP"}]}""";

    private readonly string? _originalKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
    private readonly string? _originalModel = Environment.GetEnvironmentVariable("GEMINI_MODEL");
    private readonly FakeTimeProvider _clock = new();
    private ServiceProvider? _provider;

    public void Dispose()
    {
        _provider?.Dispose();
        Environment.SetEnvironmentVariable("GEMINI_API_KEY", _originalKey);
        Environment.SetEnvironmentVariable("GEMINI_MODEL", _originalModel);
    }

    /// <summary>Answers the n-th call (from 0) to a model, and records which models were called.</summary>
    private sealed class FakeGemini(Func<string, int, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        private readonly SemaphoreSlim _calls = new(0);

        public List<string> Models { get; } = [];

        /// <summary>Waits until the service has made its next call.</summary>
        public async Task NextCallAsync() =>
            Assert.True(await _calls.WaitAsync(TimeSpan.FromSeconds(30)), "Gemini was not called.");

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var model = request.RequestUri!.Segments[^1].Split(':')[0];
            var call = Models.Count(m => m == model);
            Models.Add(model);
            var response = answer(model, call, ct);
            _calls.Release();
            return response;
        }
    }

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status) { Content = new StringContent("overloaded") };

    private static HttpResponseMessage Ok() => new(HttpStatusCode.OK) { Content = new StringContent(OkBody, Encoding.UTF8, "application/json") };

    private static async Task<HttpResponseMessage> Hang(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        throw new InvalidOperationException("Unreachable");
    }

    private Task<AIChatResponse> StartChat(FakeGemini gemini, string model = Primary, CancellationToken ct = default)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["GEMINI_API_KEY"] = "test-api-key", ["GEMINI_MODEL"] = model })
            .Build());
        services.AddSingleton<TimeProvider>(_clock);
        services.Configure<AiLimitsOptions>(_ => { });
        services.AddGeminiChat().ConfigurePrimaryHttpMessageHandler(() => gemini);
        _provider = services.BuildServiceProvider();

        var service = _provider.GetRequiredService<IAIChatService>();
        // Clear after construction, in case LoadDotEnvIfPresent loaded values from a .env file.
        Environment.SetEnvironmentVariable("GEMINI_API_KEY", null);
        Environment.SetEnvironmentVariable("GEMINI_MODEL", null);

        return service.ChatAsync("Hello", [], BoardSeed.Create(), "en", ct);
    }

    /// <summary>Moves the fake clock through the backoffs until the chat finishes, and returns its result or throws its error.</summary>
    private async Task<AIChatResponse> FinishAsync(Task<AIChatResponse> chat)
    {
        for (var i = 0; !chat.IsCompleted; i++)
        {
            Assert.True(i < 1000, "The chat never finished.");
            _clock.Advance(TimeSpan.FromMilliseconds(100));
            // Lets the continuations that the clock released run before it moves on.
            await Task.WhenAny(chat, Task.Delay(1));
        }
        return await chat;
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task RetriesTheSameModel_AfterABackoff_WhenTheFailureIsTemporary(HttpStatusCode status)
    {
        var gemini = new FakeGemini((_, call, _) => Task.FromResult(call == 0 ? Status(status) : Ok()));

        var chat = StartChat(gemini);

        // The fake answers at once, so only a backoff can keep the second call from having happened already.
        Assert.Equal([Primary], gemini.Models);
        Assert.Equal("Hi", (await FinishAsync(chat)).Reply);
        Assert.Equal([Primary, Primary], gemini.Models);
    }

    [Fact]
    public async Task UsesTheFallbackModel_WhenRetriesAreExhausted()
    {
        var gemini = new FakeGemini((model, _, _) =>
            Task.FromResult(model == Primary ? Status(HttpStatusCode.ServiceUnavailable) : Ok()));

        var chat = FinishAsync(StartChat(gemini));

        Assert.Equal("Hi", (await chat).Reply);
        Assert.Equal([Primary, Primary, Primary, Fallback], gemini.Models);
    }

    [Fact]
    public async Task ReportsBusy_WhenBothModelsStayOverloaded()
    {
        var gemini = new FakeGemini((_, _, _) => Task.FromResult(Status(HttpStatusCode.ServiceUnavailable)));

        var chat = FinishAsync(StartChat(gemini));

        await Assert.ThrowsAsync<AiBusyException>(() => chat);
        Assert.Equal([Primary, Primary, Primary, Fallback, Fallback, Fallback], gemini.Models);
    }

    [Fact]
    public async Task DoesNotFallBackToTheSameModel()
    {
        var gemini = new FakeGemini((_, _, _) => Task.FromResult(Status(HttpStatusCode.ServiceUnavailable)));

        var chat = FinishAsync(StartChat(gemini, model: Fallback));

        await Assert.ThrowsAsync<AiBusyException>(() => chat);
        Assert.Equal([Fallback, Fallback, Fallback], gemini.Models);
    }

    [Fact]
    public async Task IgnoresALongRetryAfter()
    {
        var gemini = new FakeGemini((model, _, _) =>
        {
            var response = model == Primary ? Status(HttpStatusCode.TooManyRequests) : Ok();
            response.Headers.RetryAfter = new(TimeSpan.FromSeconds(60));
            return Task.FromResult(response);
        });

        Assert.Equal("Hi", (await FinishAsync(StartChat(gemini))).Reply);
        // Honouring the header would use up the first model's time after one call.
        Assert.Equal([Primary, Primary, Primary, Fallback], gemini.Models);
    }

    [Fact]
    public async Task MovesToTheFallbackModel_WhenTheFirstModelHangs()
    {
        var gemini = new FakeGemini((model, _, ct) => model == Primary ? Hang(ct) : Task.FromResult(Ok()));

        var chat = StartChat(gemini);
        await gemini.NextCallAsync();
        _clock.Advance(GeminiResilience.PerModelTimeout);

        Assert.Equal("Hi", (await FinishAsync(chat)).Reply);
        Assert.Equal([Primary, Fallback], gemini.Models);
    }

    [Fact]
    public async Task ReportsBusy_AtTheTotalTimeLimit_WhenBothModelsHang()
    {
        var gemini = new FakeGemini((_, _, ct) => Hang(ct));

        var chat = StartChat(gemini);
        await gemini.NextCallAsync();
        _clock.Advance(GeminiResilience.PerModelTimeout);
        await gemini.NextCallAsync();
        var remaining = GeminiResilience.TotalTimeout - GeminiResilience.PerModelTimeout;
        Assert.True(remaining < GeminiResilience.PerModelTimeout, "The fallback model would time out before the total limit.");
        _clock.Advance(remaining);

        await Assert.ThrowsAsync<AiBusyException>(() => chat.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal([Primary, Fallback], gemini.Models);
    }

    [Fact]
    public async Task DoesNotRetry_WhenTheRequestItselfIsRejected()
    {
        var gemini = new FakeGemini((_, _, _) => Task.FromResult(Status(HttpStatusCode.BadRequest)));

        var chat = FinishAsync(StartChat(gemini));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => chat);
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Equal([Primary], gemini.Models);
    }

    [Fact]
    public async Task StopsWithoutReportingBusy_WhenTheCallerCancels()
    {
        using var caller = new CancellationTokenSource();
        var gemini = new FakeGemini((_, _, ct) =>
        {
            caller.Cancel();
            return Hang(ct);
        });

        var chat = FinishAsync(StartChat(gemini, ct: caller.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => chat);
        Assert.Equal([Primary], gemini.Models);
    }
}
