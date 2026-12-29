namespace KanbanStudio.Api.Data.Entities;

/// <summary>One user's AI conversation about a board. Nothing writes these yet (docs/DB_MIGRATION_PLAN.md, R3).</summary>
public class ChatSession : ITenantOwned
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public long BoardId { get; set; }
    public long UserId { get; set; }
    public string? Title { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Board Board { get; set; } = null!;
    public User User { get; set; } = null!;
    public List<ChatMessage> Messages { get; set; } = [];
}
