using KanbanStudio.Api.Models;

namespace KanbanStudio.Api.Services;

/// <summary>
/// The daily AI chat quota: a per-tenant limit and a site-wide limit, both counted per UTC day in the database
/// so every Cloud Run instance sees the same numbers.
/// </summary>
public interface IAiUsageService
{
    /// <summary>The current tenant's usage today, without using any of it.</summary>
    Task<ChatUsage> GetUsageAsync(CancellationToken ct = default);

    /// <summary>
    /// Uses one request of today's quota if the tenant and the site both have some left. A request counts as soon
    /// as it is allowed, before Gemini is called, so failed requests cannot be used to get around the limit; only
    /// <see cref="RefundAsync"/> gives one back.
    /// </summary>
    Task<AiQuotaResult> TryConsumeAsync(CancellationToken ct = default);

    /// <summary>
    /// Gives back the request that <paramref name="consumed"/> used, on the day it was counted, for when the AI was
    /// too busy to answer. Returns the tenant's usage today.
    /// </summary>
    Task<ChatUsage> RefundAsync(AiQuotaResult consumed, CancellationToken ct = default);
}

/// <param name="Allowed">Whether the request may go ahead.</param>
/// <param name="Usage">The tenant's usage after this attempt.</param>
/// <param name="RejectionDetail">When not allowed, a message for the user saying which limit was reached.</param>
public record AiQuotaResult(bool Allowed, ChatUsage Usage, string? RejectionDetail = null);
