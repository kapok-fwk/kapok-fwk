using Kapok.BusinessLayer;
using Xunit;

namespace Kapok.Core.UnitTest.Filter;

public class StructuredFilterTest
{
    private class Item
    {
        public string? Name { get; set; }
        public int Number { get; set; }
    }

    [Fact]
    public void PropertyFilterStringFilterToFilterNodeTest()
    {
        var filter = new PropertyFilterStringFilter<Item>(nameof(Item.Name)) { FilterString = "Sm*" };

        var node = Assert.IsType<ComparisonFilterNode>(((IStructuredFilter)filter).ToFilterNode());
        Assert.Equal(FilterOperator.IStartsWith, node.Operator);
        Assert.Equal("Sm", node.Value);
    }

    [Fact]
    public void PropertyFilterStringFilterToFilterNodeIsNullWhenEmptyTest()
    {
        var filter = new PropertyFilterStringFilter<Item>(nameof(Item.Name)) { FilterString = null };
        Assert.Null(((IStructuredFilter)filter).ToFilterNode());
    }

    [Fact]
    public void PropertyStaticFilterToFilterNodeTest()
    {
        var filter = new PropertyStaticFilter<Item>(nameof(Item.Number)) { FilterValue = 5 };

        var node = Assert.IsType<ComparisonFilterNode>(((IStructuredFilter)filter).ToFilterNode());
        Assert.Equal(FilterOperator.Eq, node.Operator);
        Assert.Equal(5, node.Value);
    }

    [Fact]
    public void PropertyFilterCollectionAndsChildrenTest()
    {
        var collection = new PropertyFilterCollection<Item>();
        collection.Properties.Add(new PropertyStaticFilter<Item>(nameof(Item.Number)) { FilterValue = 5 });
        collection.Properties.Add(new PropertyFilterStringFilter<Item>(nameof(Item.Name)) { FilterString = "Sm*" });

        var node = Assert.IsType<LogicalFilterNode>(((IStructuredFilter)collection).ToFilterNode());
        Assert.Equal(FilterOperator.And, node.Operator);
        Assert.Equal(2, node.Children.Count);
    }

    [Fact]
    public void PropertyFilterCollectionSingleChildIsNotWrappedTest()
    {
        var collection = new PropertyFilterCollection<Item>();
        collection.Properties.Add(new PropertyStaticFilter<Item>(nameof(Item.Number)) { FilterValue = 5 });

        var node = Assert.IsType<ComparisonFilterNode>(((IStructuredFilter)collection).ToFilterNode());
        Assert.Equal(FilterOperator.Eq, node.Operator);
    }

    [Fact]
    public void PropertyFilterCollectionEmptyIsNullTest()
    {
        var collection = new PropertyFilterCollection<Item>();
        Assert.Null(((IStructuredFilter)collection).ToFilterNode());
    }
}
