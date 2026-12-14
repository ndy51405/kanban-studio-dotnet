using KanbanStudio.Api.Limits;
using KanbanStudio.Api.Models;

namespace KanbanStudio.Api.Services;

/// <summary>
/// Checks that a board is consistent and within <see cref="BoardLimitsOptions"/> before it is saved, whether it
/// comes from the board editor (PUT /api/kanban) or from the AI.
/// </summary>
public static class BoardValidator
{
    /// <summary>Returns the problems found, or an empty list when the board can be saved.</summary>
    public static IReadOnlyList<string> Validate(BoardData? board, BoardLimitsOptions limits)
    {
        var errors = new List<string>();
        if (board?.Columns == null || board.Cards == null)
        {
            errors.Add("The board must have columns and cards.");
            return errors;
        }

        if (board.Columns.Count == 0)
        {
            errors.Add("The board must have at least one column.");
        }
        if (board.Columns.Count > limits.MaxColumns)
        {
            errors.Add($"The board has {board.Columns.Count} columns; the limit is {limits.MaxColumns}.");
        }
        if (board.Cards.Count > limits.MaxCards)
        {
            errors.Add($"The board has {board.Cards.Count} cards; the limit is {limits.MaxCards}.");
        }

        var columnIds = new HashSet<string>();
        var placedCards = new HashSet<string>();
        foreach (var column in board.Columns)
        {
            if (column == null)
            {
                errors.Add("A column is empty.");
                continue;
            }

            CheckId(column.Id, "column", limits, errors);
            if (!columnIds.Add(column.Id ?? string.Empty))
            {
                errors.Add($"Column id '{column.Id}' is used more than once.");
            }
            CheckText(column.Title, $"Column '{column.Id}' title", limits.ColumnTitleMaxChars, required: true, errors);

            foreach (var cardId in column.CardIds ?? [])
            {
                if (cardId == null || !board.Cards.ContainsKey(cardId))
                {
                    errors.Add($"Column '{column.Id}' lists card '{cardId}', which does not exist.");
                }
                else if (!placedCards.Add(cardId))
                {
                    errors.Add($"Card '{cardId}' appears in more than one place.");
                }
            }
        }

        foreach (var (key, card) in board.Cards)
        {
            if (card == null)
            {
                errors.Add($"Card '{key}' is empty.");
                continue;
            }

            CheckId(card.Id, "card", limits, errors);
            if (card.Id != key)
            {
                errors.Add($"Card '{key}' is stored under a different id ('{card.Id}').");
            }
            CheckText(card.Title, $"Card '{key}' title", limits.CardTitleMaxChars, required: true, errors);
            CheckText(card.Details, $"Card '{key}' details", limits.CardDetailsMaxChars, required: false, errors);

            if (!placedCards.Contains(key))
            {
                errors.Add($"Card '{key}' is not in any column.");
            }
        }

        return errors;
    }

    private static void CheckId(string? id, string kind, BoardLimitsOptions limits, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            errors.Add($"A {kind} has no id.");
        }
        else if (id.Length > limits.IdMaxChars)
        {
            errors.Add($"A {kind} id is longer than {limits.IdMaxChars} characters.");
        }
    }

    private static void CheckText(string? text, string what, int maxChars, bool required, List<string> errors)
    {
        if (required && string.IsNullOrWhiteSpace(text))
        {
            errors.Add($"{what} is empty.");
        }
        else if (text != null && text.Length > maxChars)
        {
            errors.Add($"{what} is longer than {maxChars} characters.");
        }
    }
}
