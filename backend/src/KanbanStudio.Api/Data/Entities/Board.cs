namespace KanbanStudio.Api.Data.Entities;

/// <summary>
/// A tenant's kanban board (one board per tenant). Every change to its content first updates this row, which locks it,
/// so writes to one board run one after the other.
/// </summary>
/// <remarks>
/// The table still has <c>board_json</c>, which release R2 reads and writes. Nothing here uses it any more
/// (docs/DB_MIGRATION_PLAN.md, section 6).
/// </remarks>
public class Board : ITenantOwned
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public string Name { get; set; } = "Kanban Studio";

    /// <summary>
    /// The board as it was before the last AI change (a <see cref="BoardSnapshot"/>), so the user can undo it; null
    /// when there is nothing to undo.
    /// </summary>
    public string? PreviousBoardJson { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Tenant Tenant { get; set; } = null!;
    public List<BoardColumn> Columns { get; set; } = [];
    public List<Card> Cards { get; set; } = [];
}
