using System.Globalization;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Limits;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KanbanStudio.Api.Services;

/// <summary>
/// Counts AI chat requests per tenant per UTC day in the <c>ai_usage</c> table, so every Cloud Run instance
/// enforces the same daily quota.
/// </summary>
public class AiUsageService : IAiUsageService
{
    private readonly KanbanDbContext _db;
    private readonly AiLimitsOptions _limits;
    private readonly TimeProvider _time;
    private readonly ILogger<AiUsageService> _logger;
    private readonly int _dailyLimit;

    public AiUsageService(
        KanbanDbContext db, IOptions<AiLimitsOptions> limits, TimeProvider time, ILogger<AiUsageService> logger, ITenantContext tenant)
    {
        _db = db;
        _limits = limits.Value;
        _time = time;
        _logger = logger;
        // A Guest's tenant has its own, smaller quota; upgrading issues a token without the guest claim.
        _dailyLimit = tenant.IsGuest ? _limits.DailyPerGuestTenant : _limits.DailyPerTenant;
    }

    public async Task<ChatUsage> GetUsageAsync(CancellationToken ct = default)
    {
        var today = Today();
        return Usage(await UsedTodayAsync(today, ct), today);
    }

    public async Task<AiQuotaResult> TryConsumeAsync(CancellationToken ct = default)
    {
        var tenantId = _db.CurrentTenantId
            ?? throw new InvalidOperationException("AI usage can only be counted for a signed-in tenant.");
        var today = Today();
        var resetsAt = ResetsAt(today).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

        // Best effort: concurrent requests can all pass this check before any of them is counted, so the site
        // may go a few requests over DailyGlobal. That is acceptable for a cost guard; the per-tenant limit
        // below is exact.
        var siteTotal = await _db.AiUsage.IgnoreQueryFilters()
            .Where(u => u.UsageDate == today)
            .SumAsync(u => u.Count, ct);
        if (siteTotal >= _limits.DailyGlobal)
        {
            _logger.LogWarning("Site-wide daily AI limit of {Limit} reached", _limits.DailyGlobal);
            return await RejectAsync(today,
                $"The AI assistant has reached its daily limit for the whole site. Please try again after {resetsAt} UTC.", ct);
        }

        var tenantLimitDetail = $"You've used all {_dailyLimit} AI requests for today. Your quota resets at {resetsAt} UTC.";
        if (_dailyLimit <= 0)
        {
            return await RejectAsync(today, tenantLimitDetail, ct);
        }

        // One statement, so concurrent requests on different instances cannot both take the last request:
        // ON CONFLICT locks the row, and the WHERE leaves it unchanged (returning nothing) once the limit is hit.
        var counts = await _db.Database.SqlQuery<int>($"""
            INSERT INTO ai_usage (tenant_id, usage_date, count) VALUES ({tenantId}, {today}, 1)
            ON CONFLICT (tenant_id, usage_date) DO UPDATE SET count = ai_usage.count + 1
            WHERE ai_usage.count < {_dailyLimit}
            RETURNING count AS "Value"
            """).ToListAsync(ct);

        return counts.Count == 0
            ? await RejectAsync(today, tenantLimitDetail, ct)
            : new AiQuotaResult(true, Usage(counts[0], today));
    }

    public async Task<ChatUsage> RefundAsync(AiQuotaResult consumed, CancellationToken ct = default)
    {
        var tenantId = _db.CurrentTenantId
            ?? throw new InvalidOperationException("AI usage can only be refunded for a signed-in tenant.");
        // The day may have changed while Gemini was being called.
        var usageDate = DateOnly.FromDateTime(consumed.Usage.ResetsAt.UtcDateTime).AddDays(-1);

        await _db.Database.ExecuteSqlAsync($"""
            UPDATE ai_usage SET count = count - 1
            WHERE tenant_id = {tenantId} AND usage_date = {usageDate} AND count > 0
            """, ct);

        return await GetUsageAsync(ct);
    }

    private async Task<AiQuotaResult> RejectAsync(DateOnly today, string detail, CancellationToken ct) =>
        new(false, Usage(await UsedTodayAsync(today, ct), today), detail);

    private DateOnly Today() => DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);

    private static DateTimeOffset ResetsAt(DateOnly today) =>
        new(today.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private Task<int> UsedTodayAsync(DateOnly today, CancellationToken ct) =>
        _db.AiUsage.Where(u => u.UsageDate == today).Select(u => u.Count).FirstOrDefaultAsync(ct);

    private ChatUsage Usage(int used, DateOnly today) => new()
    {
        UsedToday = used,
        DailyLimit = _dailyLimit,
        RemainingToday = Math.Max(0, _dailyLimit - used),
        ResetsAt = ResetsAt(today),
        MessageMaxChars = _limits.MessageMaxChars,
        HistoryMaxMessages = _limits.HistoryMaxMessages,
        HistoryMaxTotalChars = _limits.HistoryMaxTotalChars,
    };
}
