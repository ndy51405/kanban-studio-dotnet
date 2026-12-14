using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

namespace KanbanStudio.Api.Auth;

/// <summary>
/// Limits for the endpoints a public deployment needs to protect: sign-in/registration (password guessing,
/// sign-up spam) per client IP, and AI chat (Gemini cost) per tenant and per client IP. Limits are per minute, per instance.
/// </summary>
public static class RateLimits
{
    public const string Auth = "auth";
    public const string Chat = "chat";

    public static IServiceCollection AddKanbanRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var authPerMinute = configuration.GetValue("RateLimiting:AuthPerMinute", 10);
        var chatPerMinute = configuration.GetValue("RateLimiting:ChatPerMinute", 10);
        var chatPerIpPerMinute = configuration.GetValue("AiLimits:ChatPerIpPerMinute", 30);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                await context.HttpContext.Response.WriteAsJsonAsync(
                    new { detail = "Too many requests. Please wait a minute and try again." }, ct);
            };

            options.AddPolicy(Auth, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => PerMinute(authPerMinute)));

            options.AddPolicy(Chat, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.GetTenantId()?.ToString() ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => PerMinute(chatPerMinute)));

            // The per-tenant "chat" policy cannot stop one client spreading requests over many accounts, so AI
            // chat is also limited per client IP. The global limiter runs in addition to the endpoint policy.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                HttpMethods.IsPost(context.Request.Method) && context.Request.Path.StartsWithSegments("/api/chat")
                    ? RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => PerMinute(chatPerIpPerMinute))
                    : RateLimitPartition.GetNoLimiter(string.Empty));
        });

        // Cloud Run's front end appends the caller's address to X-Forwarded-For. Trusting only that last entry
        // (ForwardLimit = 1) gives the real client IP without letting callers spoof it.
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        return services;
    }

    private static FixedWindowRateLimiterOptions PerMinute(int permits) => new()
    {
        PermitLimit = permits,
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0,
    };
}
