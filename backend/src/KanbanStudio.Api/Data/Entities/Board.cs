namespace KanbanStudio.Api.Data.Entities;

public class Board
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string BoardJson { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; }

    public User User { get; set; } = null!;
}
