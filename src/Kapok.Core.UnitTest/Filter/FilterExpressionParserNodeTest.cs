using Kapok.BusinessLayer;
using Kapok.BusinessLayer.FilterParsing;
using Xunit;

namespace Kapok.Core.UnitTest.Filter;

/// <summary>
/// Pins down FilterExpressionParser.ParseToNode()'s DSL-to-node mapping (docs/filter-operators.md) —
/// the wire vocabulary a decoded filter uses is only meaningful if the parser that feeds
/// PropertyFilterStringFilter.ToFilterNode() (WP2) actually produces it.
/// </summary>
public class FilterExpressionParserNodeTest
{
    private class Item
    {
        public string? Name { get; set; }
        public int Number { get; set; }
    }

    private static IFilterNode ParseNode(string propertyName, string filterString)
    {
        var parser = new FilterExpressionParser(typeof(Item), propertyName, filterString);
        return parser.ParseToNode();
    }

    [Fact]
    public void BareValueIsEqTest()
    {
        var node = Assert.IsType<ComparisonFilterNode>(ParseNode(nameof(Item.Name), "Hello"));
        Assert.Equal(FilterOperator.Eq, node.Operator);
        Assert.Equal("Hello", node.Value);
    }

    [Fact]
    public void NotEqualTest()
    {
        var node = Assert.IsType<ComparisonFilterNode>(ParseNode(nameof(Item.Number), "!= 5"));
        Assert.Equal(FilterOperator.Neq, node.Operator);
        Assert.Equal(5, node.Value);
    }

    [Theory]
    [InlineData("> 5", FilterOperator.Gt)]
    [InlineData(">= 5", FilterOperator.Gte)]
    [InlineData("< 5", FilterOperator.Lt)]
    [InlineData("<= 5", FilterOperator.Lte)]
    public void RelationalOperatorsTest(string filterString, FilterOperator expectedOperator)
    {
        var node = Assert.IsType<ComparisonFilterNode>(ParseNode(nameof(Item.Number), filterString));
        Assert.Equal(expectedOperator, node.Operator);
        Assert.Equal(5, node.Value);
    }

    [Fact]
    public void NullLiteralFoldsToNullOperatorTest()
    {
        var eqNull = Assert.IsType<ComparisonFilterNode>(ParseNode(nameof(Item.Name), "= null"));
        Assert.Equal(FilterOperator.Null, eqNull.Operator);
        Assert.Equal(true, eqNull.Value);

        var neqNull = Assert.IsType<ComparisonFilterNode>(ParseNode(nameof(Item.Name), "!= null"));
        Assert.Equal(FilterOperator.Null, neqNull.Operator);
        Assert.Equal(false, neqNull.Value);
    }

    [Fact]
    public void LeadingWildcardNarrowsToEndsWithTest()
    {
        var node = Assert.IsType<ComparisonFilterNode>(ParseNode(nameof(Item.Name), "*World"));
        Assert.Equal(FilterOperator.IEndsWith, node.Operator);
        Assert.Equal("World", node.Value);
    }

    [Fact]
    public void TrailingWildcardNarrowsToStartsWithTest()
    {
        var node = Assert.IsType<ComparisonFilterNode>(ParseNode(nameof(Item.Name), "Hello*"));
        Assert.Equal(FilterOperator.IStartsWith, node.Operator);
        Assert.Equal("Hello", node.Value);
    }

    [Fact]
    public void EnclosingWildcardNarrowsToContainsTest()
    {
        var node = Assert.IsType<ComparisonFilterNode>(ParseNode(nameof(Item.Name), "*ell*"));
        Assert.Equal(FilterOperator.IContains, node.Operator);
        Assert.Equal("ell", node.Value);
    }

    [Fact]
    public void InteriorWildcardStaysGeneralLikeTest()
    {
        var node = Assert.IsType<ComparisonFilterNode>(ParseNode(nameof(Item.Name), "Hello*World"));
        Assert.Equal(FilterOperator.ILike, node.Operator);
        Assert.Equal("Hello*World", node.Value);
    }

    [Fact]
    public void NegatedWildcardWrapsInNotTest()
    {
        var node = Assert.IsType<LogicalFilterNode>(ParseNode(nameof(Item.Name), "!Hello*"));
        Assert.Equal(FilterOperator.Not, node.Operator);
        var inner = Assert.IsType<ComparisonFilterNode>(node.Children[0]);
        Assert.Equal(FilterOperator.IStartsWith, inner.Operator);
        Assert.Equal("Hello", inner.Value);
    }

    [Fact]
    public void ExplicitTildeOperatorTest()
    {
        // NOTE: a '*'/'?' anywhere in the filter string always takes the top-level wildcard fast path
        // (see ParseToNode()'s second branch), even inside an explicit '~'/'!~' expression — that is
        // pre-existing behaviour, unchanged from before ParseToNode() existed. So this only exercises
        // the explicit-operator grammar with a pattern that has no wildcard characters of its own.
        var node = Assert.IsType<ComparisonFilterNode>(ParseNode(nameof(Item.Name), "~ Hello"));
        Assert.Equal(FilterOperator.ILike, node.Operator);
        Assert.Equal("Hello", node.Value);

        var negated = Assert.IsType<LogicalFilterNode>(ParseNode(nameof(Item.Name), "!~ Hello"));
        Assert.Equal(FilterOperator.Not, negated.Operator);
    }

    [Fact]
    public void BooleanCompositionTest()
    {
        var and = Assert.IsType<LogicalFilterNode>(ParseNode(nameof(Item.Number), "> 1 & < 5"));
        Assert.Equal(FilterOperator.And, and.Operator);
        Assert.Equal(2, and.Children.Count);

        var or = Assert.IsType<LogicalFilterNode>(ParseNode(nameof(Item.Number), "1 | 2"));
        Assert.Equal(FilterOperator.Or, or.Operator);
        Assert.Equal(2, or.Children.Count);
    }

    [Fact]
    public void ArithmeticOnConstantsFoldsTest()
    {
        var node = Assert.IsType<ComparisonFilterNode>(ParseNode(nameof(Item.Number), "= 2 + 3"));
        Assert.Equal(FilterOperator.Eq, node.Operator);
        Assert.Equal(5, node.Value);
    }

    [Fact]
    public void ParseIsExpressedInTermsOfParseToNodeTest()
    {
        // Parse() must compile exactly what ParseToNode() describes.
        var parser1 = new FilterExpressionParser(typeof(Item), nameof(Item.Number), "> 5");
        var node = parser1.ParseToNode();
        var fromNode = FilterNodeCompiler.ToExpression(node, typeof(Item), EfCoreFilterOperatorProvider.Instance);

        var parser2 = new FilterExpressionParser(typeof(Item), nameof(Item.Number), "> 5");
        var fromParse = parser2.Parse();

        Assert.Equal(fromNode.ToString(), fromParse.ToString());
    }
}
