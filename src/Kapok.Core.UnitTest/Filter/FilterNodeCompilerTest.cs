using Kapok.BusinessLayer;
using Xunit;

namespace Kapok.Core.UnitTest.Filter;

public class FilterNodeCompilerTest
{
    private enum Status
    {
        Open,
        Closed
    }

    private class Item
    {
        public int Number { get; set; }
        public int? NullableNumber { get; set; }
        public string? Name { get; set; }
        public Status Status { get; set; }
        public List<string>? Tags { get; set; }
    }

    private static readonly Item[] Items =
    {
        new() { Number = 1, NullableNumber = 1, Name = "Alpha", Status = Status.Open, Tags = new List<string> { "a" } },
        new() { Number = 2, NullableNumber = null, Name = "beta", Status = Status.Closed, Tags = new List<string>() },
        new() { Number = 3, NullableNumber = 3, Name = "Gamma", Status = Status.Open, Tags = null },
        new() { Number = 4, NullableNumber = 4, Name = null, Status = Status.Closed, Tags = new List<string> { "b", "c" } },
    };

    private static IEnumerable<Item> Filtered(IFilterNode node, IFilterOperatorProvider? provider = null)
    {
        var expr = FilterNodeCompiler.ToExpression<Item>(node, provider).Compile();
        return Items.Where(expr);
    }

    [Fact]
    public void EqTest()
    {
        var result = Filtered(new ComparisonFilterNode("Number", FilterOperator.Eq, 2));
        Assert.Equal(new[] { 2 }, result.Select(i => i.Number));
    }

    [Fact]
    public void NeqTest()
    {
        var result = Filtered(new ComparisonFilterNode("Number", FilterOperator.Neq, 2));
        Assert.Equal(new[] { 1, 3, 4 }, result.Select(i => i.Number));
    }

    [Fact]
    public void RelationalOperatorsTest()
    {
        Assert.Equal(new[] { 3, 4 }, Filtered(new ComparisonFilterNode("Number", FilterOperator.Gt, 2)).Select(i => i.Number));
        Assert.Equal(new[] { 2, 3, 4 }, Filtered(new ComparisonFilterNode("Number", FilterOperator.Gte, 2)).Select(i => i.Number));
        Assert.Equal(new[] { 1 }, Filtered(new ComparisonFilterNode("Number", FilterOperator.Lt, 2)).Select(i => i.Number));
        Assert.Equal(new[] { 1, 2 }, Filtered(new ComparisonFilterNode("Number", FilterOperator.Lte, 2)).Select(i => i.Number));
    }

    [Fact]
    public void StringRelationalOperatorsTest()
    {
        // string.Compare(string, string) — the same 2-arg overload ExpressionHelper.GenerateGreaterThan
        // already used for strings — is culture-aware, so case is a secondary sort key: "Alpha" < "beta" < "Gamma".
        // string.Compare treats null as sorting before every string, so item 4 (Name == null) matches too.
        var result = Filtered(new ComparisonFilterNode("Name", FilterOperator.Lt, "beta"));
        Assert.Equal(new[] { "Alpha", null }, result.Select(i => i.Name));
    }

    [Fact]
    public void InTest()
    {
        var node = new ComparisonFilterNode("Number", FilterOperator.In, values: new object?[] { 1, 3 });
        Assert.Equal(new[] { 1, 3 }, Filtered(node).Select(i => i.Number));
    }

    [Fact]
    public void BetweenTest()
    {
        var node = new ComparisonFilterNode("Number", FilterOperator.Between, values: new object?[] { 2, 3 });
        Assert.Equal(new[] { 2, 3 }, Filtered(node).Select(i => i.Number));
    }

    [Fact]
    public void NullTest()
    {
        Assert.Equal(new[] { 2 }, Filtered(new ComparisonFilterNode("NullableNumber", FilterOperator.Null, true)).Select(i => i.Number));
        Assert.Equal(new[] { 1, 3, 4 }, Filtered(new ComparisonFilterNode("NullableNumber", FilterOperator.Null, false)).Select(i => i.Number));
    }

    [Fact]
    public void EmptyTest_String()
    {
        // 4 has Name == null, which counts as empty
        Assert.Equal(new[] { 4 }, Filtered(new ComparisonFilterNode("Name", FilterOperator.Empty, true)).Select(i => i.Number));
        Assert.Equal(new[] { 1, 2, 3 }, Filtered(new ComparisonFilterNode("Name", FilterOperator.Empty, false)).Select(i => i.Number));
    }

    [Fact]
    public void EmptyTest_Collection()
    {
        // 2 has an empty list, 3 has a null list — both count as empty
        Assert.Equal(new[] { 2, 3 }, Filtered(new ComparisonFilterNode("Tags", FilterOperator.Empty, true)).Select(i => i.Number));
        Assert.Equal(new[] { 1, 4 }, Filtered(new ComparisonFilterNode("Tags", FilterOperator.Empty, false)).Select(i => i.Number));
    }

    [Fact]
    public void EnumEqTest()
    {
        var result = Filtered(new ComparisonFilterNode("Status", FilterOperator.Eq, Status.Closed));
        Assert.Equal(new[] { 2, 4 }, result.Select(i => i.Number));
    }

    [Fact]
    public void AndOrNotCompositionTest()
    {
        var and = new LogicalFilterNode(FilterOperator.And,
            new ComparisonFilterNode("Status", FilterOperator.Eq, Status.Open),
            new ComparisonFilterNode("Number", FilterOperator.Gt, 1));
        Assert.Equal(new[] { 3 }, Filtered(and).Select(i => i.Number));

        var or = new LogicalFilterNode(FilterOperator.Or,
            new ComparisonFilterNode("Number", FilterOperator.Eq, 1),
            new ComparisonFilterNode("Number", FilterOperator.Eq, 4));
        Assert.Equal(new[] { 1, 4 }, Filtered(or).Select(i => i.Number));

        var not = new LogicalFilterNode(FilterOperator.Not, new ComparisonFilterNode("Status", FilterOperator.Eq, Status.Open));
        Assert.Equal(new[] { 2, 4 }, Filtered(not).Select(i => i.Number));
    }

    [Theory]
    [InlineData(FilterOperator.IContains, "ETA", true)] // matches "beta" case-insensitively
    [InlineData(FilterOperator.Contains, "ETA", false)] // ordinal: no match
    public void ContainsCaseSensitivityTest(FilterOperator op, string value, bool expectMatch)
    {
        var node = new ComparisonFilterNode("Name", op, value);
        var matched = Filtered(node).Any(i => i.Name == "beta");
        Assert.Equal(expectMatch, matched);
    }

    [Fact]
    public void StartsWithAndEndsWithTest()
    {
        Assert.Equal(new[] { "Alpha" }, Filtered(new ComparisonFilterNode("Name", FilterOperator.IStartsWith, "al")).Select(i => i.Name));
        Assert.Equal(new[] { "Gamma" }, Filtered(new ComparisonFilterNode("Name", FilterOperator.IEndsWith, "MA")).Select(i => i.Name));
    }

    [Fact]
    public void LikeWildcardTest()
    {
        // '?' matches exactly one character; only "Alpha" fits A?pha
        var node = new ComparisonFilterNode("Name", FilterOperator.ILike, "A?pha");
        Assert.Equal(new[] { "Alpha" }, Filtered(node).Select(i => i.Name));
    }

    [Fact]
    public void UnsupportedNodeTypeThrowsTest()
    {
        Assert.Throws<NotSupportedException>(() => FilterNodeCompiler.ToExpression<Item>(new UnknownNode()));
    }

    private sealed class UnknownNode : IFilterNode
    {
    }

    [Fact]
    public void UnknownPropertyThrowsTest()
    {
        var node = new ComparisonFilterNode("DoesNotExist", FilterOperator.Eq, 1);
        Assert.Throws<NotSupportedException>(() => FilterNodeCompiler.ToExpression<Item>(node));
    }
}
