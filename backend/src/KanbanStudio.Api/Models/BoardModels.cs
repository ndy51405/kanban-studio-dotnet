using System.Text.Json.Serialization;

namespace KanbanStudio.Api.Models;

/// <summary>One board of the tenant, without its content.</summary>
public record BoardSummary(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("name")] string Name);

/// <summary>
/// A card as /api/boards returns it. <c>Version</c> goes back in <c>If-Match</c> to change or delete the card.
/// </summary>
public record CardView(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("columnId")] string ColumnId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("details")] string Details,
    [property: JsonPropertyName("priority")] short? Priority,
    [property: JsonPropertyName("assigneeId")] long? AssigneeId,
    [property: JsonPropertyName("dueDate")] DateOnly? DueDate,
    [property: JsonPropertyName("version")] uint Version);

/// <summary>A column as /api/boards returns it, without its cards.</summary>
public record ColumnView(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("wipLimit")] int? WipLimit,
    [property: JsonPropertyName("version")] uint Version);

/// <summary>A column with the ids of its cards, in order.</summary>
public record ColumnWithCards(
    string Id, string Title, int? WipLimit, uint Version,
    [property: JsonPropertyName("cardIds")] IReadOnlyList<string> CardIds) : ColumnView(Id, Title, WipLimit, Version);

/// <summary>A whole board: the same shape as <see cref="BoardData"/>, plus versions and the other card values.</summary>
public record BoardView(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("columns")] IReadOnlyList<ColumnWithCards> Columns,
    [property: JsonPropertyName("cards")] IReadOnlyDictionary<string, CardView> Cards);

/// <summary>Body of <c>POST .../cards</c>. The card goes to the end of the column.</summary>
public class CreateCardRequest
{
    /// <summary>The id to give the card; made by the server when missing.</summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("columnId")]
    public string? ColumnId { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("details")]
    public string? Details { get; set; }

    [JsonPropertyName("priority")]
    public short? Priority { get; set; }

    [JsonPropertyName("assigneeId")]
    public long? AssigneeId { get; set; }

    [JsonPropertyName("dueDate")]
    public DateOnly? DueDate { get; set; }
}

/// <summary>
/// Body of <c>PATCH .../cards/{cardId}</c>. A property that is left out stays as it is; an explicit null clears it.
/// </summary>
public class UpdateCardRequest
{
    [JsonPropertyName("title")]
    public string? Title { get; set { field = value; HasTitle = true; } }

    [JsonPropertyName("details")]
    public string? Details { get; set { field = value; HasDetails = true; } }

    [JsonPropertyName("priority")]
    public short? Priority { get; set { field = value; HasPriority = true; } }

    [JsonPropertyName("assigneeId")]
    public long? AssigneeId { get; set { field = value; HasAssigneeId = true; } }

    [JsonPropertyName("dueDate")]
    public DateOnly? DueDate { get; set { field = value; HasDueDate = true; } }

    [JsonIgnore] public bool HasTitle { get; private set; }
    [JsonIgnore] public bool HasDetails { get; private set; }
    [JsonIgnore] public bool HasPriority { get; private set; }
    [JsonIgnore] public bool HasAssigneeId { get; private set; }
    [JsonIgnore] public bool HasDueDate { get; private set; }
}

/// <summary>
/// Body of <c>POST .../cards/{cardId}/move</c>. The card goes right after <c>beforeId</c>; if that card is not in the
/// column (any more), right before <c>afterId</c>; if neither is, to the end of the column.
/// </summary>
public class MoveCardRequest
{
    [JsonPropertyName("columnId")]
    public string? ColumnId { get; set; }

    /// <summary>The card that should come just before (above) the moved one; null at the top.</summary>
    [JsonPropertyName("beforeId")]
    public string? BeforeId { get; set; }

    /// <summary>The card that should come just after (below) the moved one; null at the bottom.</summary>
    [JsonPropertyName("afterId")]
    public string? AfterId { get; set; }
}

/// <summary>Body of <c>POST .../columns</c>. The column goes to the end of the board.</summary>
public class CreateColumnRequest
{
    /// <summary>The id to give the column; made by the server when missing.</summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("wipLimit")]
    public int? WipLimit { get; set; }
}

/// <summary>Body of <c>PATCH .../columns/{columnId}</c>; left out and null work as in <see cref="UpdateCardRequest"/>.</summary>
public class UpdateColumnRequest
{
    [JsonPropertyName("title")]
    public string? Title { get; set { field = value; HasTitle = true; } }

    [JsonPropertyName("wipLimit")]
    public int? WipLimit { get; set { field = value; HasWipLimit = true; } }

    [JsonIgnore] public bool HasTitle { get; private set; }
    [JsonIgnore] public bool HasWipLimit { get; private set; }
}
