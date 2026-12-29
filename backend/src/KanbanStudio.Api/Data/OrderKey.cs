namespace KanbanStudio.Api.Data;

/// <summary>
/// Sort keys for columns and cards, in the fractional-indexing format, so a key can always be made between two others
/// and moving a card changes only that card. Compare them ordinally (<c>COLLATE "C"</c> in PostgreSQL).
/// </summary>
/// <remarks>
/// A key is an integer part, then an optional fraction that never ends in the lowest digit. The first letter gives the
/// integer's length: a = 1 digit, b = 2 and so on upwards; Z = 1 digit, Y = 2 and so on for the integers below a0.
/// </remarks>
public static class OrderKey
{
    /// <summary>The longest key the position columns hold.</summary>
    public const int MaxLength = 64;

    private const string Digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
    private const int Base = 62;

    /// <summary>
    /// The key of the item at <paramref name="index"/> (from 0): a0…az, then b00…bzz. The
    /// BackfillBoardTables migration has the same function in SQL.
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

    /// <summary>
    /// A key that sorts after <paramref name="before"/> and before <paramref name="after"/>; null means there is no
    /// item on that side. It can be longer than <see cref="MaxLength"/> after very many inserts in one spot.
    /// </summary>
    public static string Between(string? before, string? after)
    {
        if (before != null && after != null && string.CompareOrdinal(before, after) >= 0)
        {
            throw new ArgumentException($"'{before}' does not sort before '{after}'.");
        }

        if (before == null)
        {
            if (after == null) return At(0);
            var first = IntegerPart(after);
            // The integer itself sorts before the same integer with a fraction.
            return first.Length < after.Length ? first : Step(first, -1);
        }

        var integer = IntegerPart(before);
        if (after == null) return Step(integer, +1);
        if (integer == IntegerPart(after))
        {
            return integer + Midpoint(before[integer.Length..], after[integer.Length..]);
        }
        var next = Step(integer, +1);
        return string.CompareOrdinal(next, after) < 0 ? next : integer + Midpoint(before[integer.Length..], null);
    }

    private static string IntegerPart(string key)
    {
        var digits = key[0] is >= 'a' and <= 'z' ? key[0] - 'a' + 1 : 'Z' - key[0] + 1;
        return key[..(digits + 1)];
    }

    /// <summary>The next (+1) or previous (-1) integer, changing its length when it runs out of digits.</summary>
    private static string Step(string integer, int direction)
    {
        var digits = integer[1..].ToCharArray();
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var digit = Digits.IndexOf(digits[i]) + direction;
            if (digit is >= 0 and < Base)
            {
                digits[i] = Digits[digit];
                return integer[0] + new string(digits);
            }
            digits[i] = direction > 0 ? Digits[0] : Digits[^1];
        }

        // Z and a are neighbours: Zz + 1 = a0.
        var head = (integer[0], direction) switch
        {
            ('Z', > 0) => 'a',
            ('a', < 0) => 'Z',
            var (letter, _) => (char)(letter + direction),
        };
        var length = head is >= 'a' and <= 'z' ? head - 'a' + 1 : 'Z' - head + 1;
        return head + new string(direction > 0 ? Digits[0] : Digits[^1], length);
    }

    /// <summary>A fraction between two others; "" is zero and a null <paramref name="after"/> is one.</summary>
    private static string Midpoint(string before, string? after)
    {
        if (after != null)
        {
            var shared = 0;
            while (shared < after.Length && (shared < before.Length ? before[shared] : Digits[0]) == after[shared])
            {
                shared++;
            }
            if (shared > 0)
            {
                return after[..shared] + Midpoint(shared < before.Length ? before[shared..] : "", after[shared..]);
            }
        }

        var low = before.Length > 0 ? Digits.IndexOf(before[0]) : 0;
        var high = after != null ? Digits.IndexOf(after[0]) : Base;
        if (high - low > 1)
        {
            return Digits[(low + high + 1) / 2].ToString();
        }
        return after is { Length: > 1 }
            ? after[..1]
            : Digits[low] + Midpoint(before.Length > 0 ? before[1..] : "", null);
    }
}
