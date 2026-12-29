using KanbanStudio.Api.Data.Entities;
using KanbanStudio.Api.Models;
using CardRow = KanbanStudio.Api.Data.Entities.Card;

namespace KanbanStudio.Api.Data;

/// <summary>
/// Replaces a whole board at once: for new tenants, AI changes, undo, reset and PUT /api/kanban. Changes to one card or
/// column go through <see cref="BoardEditor"/>.
/// </summary>
public static class BoardWriter
{
    /// <summary>
    /// Replaces the content of <paramref name="board"/>, which must be tracked with its Columns and Cards loaded.
    /// Rows are matched on their public id and updated in place, never deleted and recreated, so values that are not in
    /// <see cref="BoardData"/>, such as a card's priority, survive, and rows that stay the same keep their version.
    /// The caller saves the changes.
    /// </summary>
    public static void Write(KanbanDbContext db, Board board, BoardData data, DateTimeOffset now)
    {
        FillMissing(data);
        board.UpdatedAt = now;

        var columns = board.Columns.ToDictionary(c => c.PublicId);
        var cards = board.Cards.ToDictionary(c => c.PublicId);
        var columnKeys = Keys(data.Columns.Select(c => columns.GetValueOrDefault(c.Id)?.Position).ToList());

        for (var i = 0; i < data.Columns.Count; i++)
        {
            var source = data.Columns[i];
            if (!columns.Remove(source.Id, out var column))
            {
                column = new BoardColumn { PublicId = source.Id, CreatedAt = now };
                board.Columns.Add(column);
            }
            Update(column, source.Title, columnKeys[i], now);

            var cardKeys = Keys(source.CardIds
                .Select(id => cards.TryGetValue(id, out var card) && card.Column == column ? card.Position : null)
                .ToList());
            for (var j = 0; j < source.CardIds.Count; j++)
            {
                var sourceCard = data.Cards[source.CardIds[j]];
                if (!cards.Remove(sourceCard.Id, out var card))
                {
                    card = new CardRow { PublicId = sourceCard.Id, CreatedAt = now };
                    board.Cards.Add(card);
                }
                Update(card, column, sourceCard, cardKeys[j], now);
            }
        }

        // Whatever was not matched is gone from the board. Notice the moved cards first, so that removing their old
        // column does not affect them. EF Core orders the SQL: cards leave a column before it is deleted.
        db.ChangeTracker.DetectChanges();
        db.RemoveRange(cards.Values);
        db.RemoveRange(columns.Values);
    }

    /// <summary>
    /// The sort keys for a list whose items have these keys now (null for an item that is new to the list): the same
    /// keys when they are already in order, otherwise fresh ones for the whole list.
    /// </summary>
    private static List<string> Keys(List<string?> current)
    {
        var inOrder = current.All(key => key != null)
            && current.Zip(current.Skip(1)).All(pair => string.CompareOrdinal(pair.First, pair.Second) < 0);
        return inOrder ? current.ToList()! : Enumerable.Range(0, current.Count).Select(OrderKey.At).ToList();
    }

    /// <summary>The validator lets an AI-made board omit these; the tables do not.</summary>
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
