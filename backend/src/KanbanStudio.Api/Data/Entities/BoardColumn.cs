using System.ComponentModel.DataAnnotations;

namespace KanbanStudio.Api.Data.Entities;

/// <summary>One column of a board.</summary>
public class BoardColumn : ITenantOwned
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public long BoardId { get; set; }

    /// <summary>The id the API uses (<c>col-backlog</c>); unique only within its board.</summary>
    public string PublicId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;

    /// <summary>Sort key within the board, compared ordinally (see <see cref="OrderKey"/>).</summary>
    public string Position { get; set; } = string.Empty;
    public int? WipLimit { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>PostgreSQL's <c>xmin</c>, which changes on every update of the row: the version clients send in If-Match.</summary>
    [Timestamp]
    public uint Version { get; set; }

    public Board Board { get; set; } = null!;
}
