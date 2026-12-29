namespace KanbanStudio.Api.Limits;

/// <summary>
/// Size limits for a board, checked on every write (the board editor and AI changes alike).
/// Every AI request sends the whole board to Gemini, so an unbounded board makes every request expensive.
/// Bound from the <c>BoardLimits</c> configuration section. The frontend mirrors these in <c>src/lib/limits.ts</c>.
/// </summary>
public class BoardLimitsOptions
{
    public const string SectionName = "BoardLimits";

    public int MaxColumns { get; set; } = 10;
    public int MaxCards { get; set; } = 200;
    public int IdMaxChars { get; set; } = 64;
    public int ColumnTitleMaxChars { get; set; } = 100;
    public int CardTitleMaxChars { get; set; } = 200;
    public int CardDetailsMaxChars { get; set; } = 2000;

    /// <summary>Largest accepted <c>PUT /api/kanban</c> body, in bytes.</summary>
    public const long BoardRequestMaxBytes = 2 * 1024 * 1024;

    /// <summary>Largest accepted body for a change to one card or column, in bytes.</summary>
    public const long ItemRequestMaxBytes = 64 * 1024;
}
