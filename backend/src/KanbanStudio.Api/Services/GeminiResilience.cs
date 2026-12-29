using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace KanbanStudio.Api.Services;

/// <summary>
/// How AI chat copes with an overloaded Gemini: each model gets a few short retries within
/// <see cref="PerModelTimeout"/>, and <see cref="GeminiChatService"/> keeps both models together within
/// <see cref="TotalTimeout"/>.
/// </summary>
public static class GeminiResilience
{
    /// <summary>Retries per model after the first call, for 429, 5xx and connection failures.</summary>
    public const int MaxRetries = 2;

    /// <summary>
    /// Time for one model, its retries and waits included. A slow or hanging model is cut off here, not retried,
    /// so that the fallback model still has time to answer.
    /// </summary>
    public static readonly TimeSpan PerModelTimeout = TimeSpan.FromSeconds(25);

    /// <summary>Time for the whole chat request, both models included.</summary>
    public static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(45);

    public static IHttpClientBuilder AddGeminiChat(this IServiceCollection services)
    {
        // The limits above replace HttpClient's own 100-second timeout.
        var client = services.AddHttpClient<IAIChatService, GeminiChatService>(
            http => http.Timeout = Timeout.InfiniteTimeSpan);

        client.AddResilienceHandler("gemini", (pipeline, context) =>
        {
            pipeline.TimeProvider = context.ServiceProvider.GetRequiredService<TimeProvider>();
            pipeline
                .AddTimeout(PerModelTimeout)
                .AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = MaxRetries,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = TimeSpan.FromMilliseconds(500),
                    MaxDelay = TimeSpan.FromSeconds(4),
                    // Gemini may ask for a wait as long as a minute; the fallback model is a better use of the time.
                    ShouldRetryAfterHeader = false,
                });
        });

        return client;
    }
}
