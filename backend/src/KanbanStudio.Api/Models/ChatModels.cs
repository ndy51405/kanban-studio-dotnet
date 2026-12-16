using System.Text.Json.Serialization;

namespace KanbanStudio.Api.Models;

public class ChatMessage
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = string.Empty;

    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;
}

public class AIChatRequest
{
    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    [JsonPropertyName("history")]
    public List<ChatMessage> History { get; set; } = new();

    /// <summary>The interface Locale; the AI replies in it.</summary>
    [JsonPropertyName("locale")]
    public string? Locale { get; set; }
}

public class AIChatResponse
{
    [JsonPropertyName("reply")]
    public string Reply { get; set; } = string.Empty;

    [JsonPropertyName("board")]
    public BoardData? Board { get; set; }

    /// <summary>Something the user should know about this reply, such as an AI board change that was not saved.</summary>
    [JsonPropertyName("notice")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Notice { get; set; }

    /// <summary>The tenant's AI usage after this request. Set by ChatController, not by the AI service.</summary>
    [JsonPropertyName("usage")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ChatUsage? Usage { get; set; }
}

/// <summary>Today's AI usage for the current tenant, plus the limits the chat UI shows.</summary>
public class ChatUsage
{
    [JsonPropertyName("usedToday")]
    public int UsedToday { get; set; }

    [JsonPropertyName("dailyLimit")]
    public int DailyLimit { get; set; }

    [JsonPropertyName("remainingToday")]
    public int RemainingToday { get; set; }

    /// <summary>When the daily count starts over: the next UTC midnight.</summary>
    [JsonPropertyName("resetsAt")]
    public DateTimeOffset ResetsAt { get; set; }

    [JsonPropertyName("messageMaxChars")]
    public int MessageMaxChars { get; set; }

    [JsonPropertyName("historyMaxMessages")]
    public int HistoryMaxMessages { get; set; }

    [JsonPropertyName("historyMaxTotalChars")]
    public int HistoryMaxTotalChars { get; set; }
}
