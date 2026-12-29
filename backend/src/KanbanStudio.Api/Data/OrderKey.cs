namespace KanbanStudio.Api.Data;

/// <summary>
/// Sort keys for columns and cards, in the fractional-indexing format, so a key can later be made between two others.
/// Compare them ordinally (<c>COLLATE "C"</c> in PostgreSQL).
/// </summary>
public static class OrderKey
{
    private const string Digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
    private const int Base = 62;

    /// <summary>
    /// The key of the item at <paramref name="index"/> (from 0): a0…az, then b00…bzz. The R2 backfill migration has
    /// the same function in SQL (docs/DB_MIGRATION_PLAN.md, section 7).
    /// </summary>
    public static string At(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Base + Base * Base);

        if (index < Base)
        {
            return $"a{Digits[index]}";
        }
        var rest = index - Base;
        return $"b{Digits[rest / Base]}{Digits[rest % Base]}";
    }
}
