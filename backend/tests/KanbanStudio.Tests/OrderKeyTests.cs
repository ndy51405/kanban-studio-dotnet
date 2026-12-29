using KanbanStudio.Api.Data;

namespace KanbanStudio.Tests;

public class OrderKeyTests
{
    [Theory]
    [InlineData(null, null, "a0")]
    [InlineData("a0", null, "a1")]
    [InlineData("az", null, "b00")]
    [InlineData("Zz", null, "a0")]
    [InlineData(null, "a0", "Zz")]
    [InlineData(null, "Z0", "Yzz")]
    [InlineData(null, "b00", "az")]
    [InlineData(null, "a0V", "a0")]
    [InlineData("a0", "a1", "a0V")]
    [InlineData("a0", "a2", "a1")]
    [InlineData("a0", "a0V", "a0G")]
    [InlineData("a0V", "a1", "a0l")]
    [InlineData("a0", "a01", "a00V")]
    [InlineData("az", "b00", "azV")]
    [InlineData("Zz", "a0", "ZzV")]
    public void Between_MakesTheKeyInTheMiddle(string? before, string? after, string expected) =>
        Assert.Equal(expected, OrderKey.Between(before, after));

    [Theory]
    [InlineData("a1", "a0")]
    [InlineData("a1", "a1")]
    public void Between_RefusesKeysOutOfOrder(string before, string after) =>
        Assert.Throws<ArgumentException>(() => OrderKey.Between(before, after));

    [Fact]
    public void Between_AlwaysSortsBetween_WhereverItemsAreInserted()
    {
        var random = new Random(20261229);
        for (var round = 0; round < 50; round++)
        {
            var keys = Enumerable.Range(0, random.Next(0, 80)).Select(OrderKey.At).ToList();
            for (var i = 0; i < 300; i++)
            {
                // Often at an end or next to the last insert, where keys get longer or change length.
                var index = random.Next(4) switch { 0 => 0, 1 => keys.Count, 2 => keys.Count / 2, _ => random.Next(keys.Count + 1) };
                keys.Insert(index, OrderKey.Between(index > 0 ? keys[index - 1] : null, index < keys.Count ? keys[index] : null));
            }
            Assert.Equal(keys.Distinct().Order(StringComparer.Ordinal), keys);
        }
    }
}
