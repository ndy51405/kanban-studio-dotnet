using KanbanStudio.Api.Limits;
using KanbanStudio.Api.Models;
using Microsoft.Extensions.Options;

namespace KanbanStudio.Api.Services;

// PLACEHOLDER (KD-18): allows every request and counts nothing. Replaced by the database-backed implementation.
public class AiUsageService : IAiUsageService
{
    private readonly AiLimitsOptions _limits;
    private readonly TimeProvider _time;

    public AiUsageService(IOptions<AiLimitsOptions> limits, TimeProvider time)
    {
        _limits = limits.Value;
        _time = time;
    }

    public Task<ChatUsage> GetUsageAsync(CancellationToken ct = default) => Task.FromResult(Usage(0));

    public Task<AiQuotaResult> TryConsumeAsync(CancellationToken ct = default) =>
        Task.FromResult(new AiQuotaResult(true, Usage(0)));

    private ChatUsage Usage(int used)
    {
        var today = _time.GetUtcNow().UtcDateTime.Date;
        return new ChatUsage
        {
            UsedToday = used,
            DailyLimit = _limits.DailyPerTenant,
            RemainingToday = Math.Max(0, _limits.DailyPerTenant - used),
            ResetsAt = new DateTimeOffset(today.AddDays(1), TimeSpan.Zero),
            MessageMaxChars = _limits.MessageMaxChars,
            HistoryMaxMessages = _limits.HistoryMaxMessages,
            HistoryMaxTotalChars = _limits.HistoryMaxTotalChars,
        };
    }
}
