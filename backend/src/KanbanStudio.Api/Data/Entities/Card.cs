using System.ComponentModel.DataAnnotations;

namespace KanbanStudio.Api.Data.Entities;

/// <summary>One card on a board. Not to be confused with the API's <see cref="Models.Card"/>.</summary>
public class Card : ITenantOwned
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public long BoardId { get; set; }
    public long ColumnId { get; set; }

    /// <summary>The id the API uses (<c>card-1</c>); unique only within its board.</summary>
    public string PublicId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;

    /// <summary>Sort key within the column, compared ordinally (see <see cref="OrderKey"/>).</summary>
    public string Position { get; set; } = string.Empty;

    /// <summary>1 to 4, or null when not set.</summary>
    public short? Priority { get; set; }
    public long? AssigneeId { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>PostgreSQL's <c>xmin</c>, which changes on every update of the row: the version clients send in If-Match.</summary>
    [Timestamp]
    public uint Version { get; set; }

    public Board Board { get; set; } = null!;
    public BoardColumn Column { get; set; } = null!;
    public User? Assignee { get; set; }
}
