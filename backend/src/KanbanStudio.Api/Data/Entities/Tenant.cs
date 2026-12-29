namespace KanbanStudio.Api.Data.Entities;

/// <summary>An isolated workspace. Every user and board belongs to exactly one tenant.</summary>
public class Tenant
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }

    public List<User> Users { get; set; } = [];
    public List<Board> Boards { get; set; } = [];
}
