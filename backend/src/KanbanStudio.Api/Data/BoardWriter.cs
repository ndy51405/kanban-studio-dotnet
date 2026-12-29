using System.Text.Json;
using KanbanStudio.Api.Data.Entities;
using KanbanStudio.Api.Models;
using CardRow = KanbanStudio.Api.Data.Entities.Card;

namespace KanbanStudio.Api.Data;

/// <summary>
/// Writes a board to both places it is stored: the <c>board_columns</c> and <c>cards</c> tables, which the app reads,
/// and <c>board_json</c>, which keeps going back to release R1 possible (docs/DB_MIGRATION_PLAN.md, section 6).
/// Every change to a board's content must go through here.
/// </summary>
public static class BoardWriter
{
    /// <summary>
    /// Replaces the content of <paramref name="board"/>, which must be tracked with its Columns and Cards loaded.
    /// Rows are matched on their public id and updated in place, never deleted and recreated, so values that are not in
    /// <see cref="BoardData"/>, such as a card's priority, survive. The caller saves the changes.
    /// </summary>
    public static void Write(KanbanDbContext db, Board board, BoardData data, DateTimeOffset now)
    {
        FillMissing(data);
        board.BoardJson = JsonSerializer.Serialize(data);
        board.UpdatedAt = now;

        var columns = board.Columns.ToDictionary(c => c.PublicId);
        var cards = board.Cards.ToDictionary(c => c.PublicId);

        for (var i = 0; i < data.Columns.Count; i++)
        {
            var source = data.Columns[i];
            if (!columns.Remove(source.Id, out var column))
            {
                column = new BoardColumn { PublicId = source.Id, CreatedAt = now };
                board.Columns.Add(column);
            }
            Update(column, source.Title, OrderKey.At(i), now);

            for (var j = 0; j < source.CardIds.Count; j++)
            {
                var sourceCard = data.Cards[source.CardIds[j]];
                if (!cards.Remove(sourceCard.Id, out var card))
                {
                    card = new CardRow { PublicId = sourceCard.Id, CreatedAt = now };
                    board.Cards.Add(card);
                }
                Update(card, column, sourceCard, OrderKey.At(j), now);
            }
        }

        // Whatever was not matched is gone from the board. Notice the moved cards first, so that removing their old
        // column does not affect them. EF Core orders the SQL: cards leave a column before it is deleted.
        db.ChangeTracker.DetectChanges();
        db.RemoveRange(cards.Values);
        db.RemoveRange(columns.Values);
    }

    /// <summary>The validator lets an AI-made board omit these; the tables do not, and both copies must be equal.</summary>
    private static void FillMissing(BoardData data)
    {
        foreach (var column in data.Columns)
        {
            column.CardIds ??= [];
        }
        foreach (var card in data.Cards.Values)
        {
            card.Details ??= string.Empty;
        }
    }

    private static void Update(BoardColumn column, string title, string position, DateTimeOffset now)
    {
        if (column.Title == title && column.Position == position)
        {
            return;
        }
        column.Title = title;
        column.Position = position;
        column.UpdatedAt = now;
    }

    private static void Update(CardRow card, BoardColumn column, Models.Card source, string position, DateTimeOffset now)
    {
        if (card.Column == column && card.Title == source.Title && card.Details == source.Details && card.Position == position)
        {
            return;
        }
        card.Column = column;
        card.Title = source.Title;
        card.Details = source.Details;
        card.Position = position;
        card.UpdatedAt = now;
    }
}
