namespace KanbanStudio.Api.Data.Entities;

/// <summary>One message of a <see cref="ChatSession"/>.</summary>
public class ChatMessage : ITenantOwned
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public long SessionId { get; set; }

    /// <summary><c>user</c> or <c>assistant</c>.</summary>
    public string Role { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public int? PromptTokens { get; set; }
    public int? CandidatesTokens { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public ChatSession Session { get; set; } = null!;
}
