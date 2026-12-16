namespace KanbanStudio.Api.Limits;

/// <summary>
/// Limits on AI chat that keep one user, or many accounts, from running up the shared Gemini quota.
/// Bound from the <c>AiLimits</c> configuration section.
/// </summary>
public class AiLimitsOptions
{
    public const string SectionName = "AiLimits";

    /// <summary>Longest message a user may send, in characters.</summary>
    public int MessageMaxChars { get; set; } = 2000;

    /// <summary>Most earlier messages a request may carry as history.</summary>
    public int HistoryMaxMessages { get; set; } = 20;

    /// <summary>Longest total length of the history messages, in characters.</summary>
    public int HistoryMaxTotalChars { get; set; } = 10000;

    /// <summary>AI chat requests each tenant may make per UTC day.</summary>
    public int DailyPerTenant { get; set; } = 50;

    /// <summary>AI chat requests a Guest's tenant may make per UTC day, in place of DailyPerTenant (docs/adr/0005).</summary>
    public int DailyPerGuestTenant { get; set; } = 10;

    /// <summary>AI chat requests the whole site may make per UTC day, across all tenants.</summary>
    public int DailyGlobal { get; set; } = 1000;

    /// <summary>AI chat requests per client IP per minute, on top of the per-tenant per-minute limit.</summary>
    public int ChatPerIpPerMinute { get; set; } = 30;

    /// <summary>Cap on the tokens Gemini may generate for one reply.</summary>
    public int MaxOutputTokens { get; set; } = 8192;

    /// <summary>Largest accepted <c>POST /api/chat</c> body, in bytes.</summary>
    public const long ChatRequestMaxBytes = 64 * 1024;
}
