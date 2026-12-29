using System.Text.Json;
using System.Text.Json.Serialization;
using KanbanStudio.Api.Data.Entities;
using KanbanStudio.Api.Models;

namespace KanbanStudio.Api.Data;

/// <summary>
/// A whole board as stored in <c>previous_board_json</c>: the same document as <see cref="BoardData"/>, plus the values
/// the AI does not see. They matter when undoing brings back a card or column that the AI deleted.
/// </summary>
public class BoardSnapshot : BoardData
{
    /// <summary>Card values by card id; only cards that have any. Absent in snapshots from before release R3.</summary>
    [JsonPropertyName("cardExtras")]
    public Dictionary<string, CardExtras> CardExtras { get; set; } = [];

    /// <summary>WIP limits by column id; only columns that have one.</summary>
    [JsonPropertyName("wipLimits")]
    public Dictionary<string, int> WipLimits { get; set; } = [];

    /// <summary>Takes the snapshot from a board whose Columns and Cards are loaded.</summary>
    public static string Take(Board board)
    {
        var cards = board.Cards.OrderBy(c => c.Position, StringComparer.Ordinal).ToList();
        return JsonSerializer.Serialize(new BoardSnapshot
        {
            Columns = board.Columns.OrderBy(c => c.Position, StringComparer.Ordinal).Select(c => new Column
            {
                Id = c.PublicId,
                Title = c.Title,
                CardIds = cards.Where(card => card.ColumnId == c.Id).Select(card => card.PublicId).ToList(),
            }).ToList(),
            Cards = cards.ToDictionary(c => c.PublicId, c => new Models.Card { Id = c.PublicId, Title = c.Title, Details = c.Details }),
            CardExtras = cards.Where(c => c.Priority != null || c.AssigneeId != null || c.DueDate != null)
                .ToDictionary(c => c.PublicId, c => new CardExtras(c.Priority, c.AssigneeId, c.DueDate)),
            WipLimits = board.Columns.Where(c => c.WipLimit != null).ToDictionary(c => c.PublicId, c => c.WipLimit!.Value),
        });
    }

    public static BoardSnapshot Read(string json) => JsonSerializer.Deserialize<BoardSnapshot>(json)!;
}

public record CardExtras(
    [property: JsonPropertyName("priority")] short? Priority,
    [property: JsonPropertyName("assigneeId")] long? AssigneeId,
    [property: JsonPropertyName("dueDate")] DateOnly? DueDate);
