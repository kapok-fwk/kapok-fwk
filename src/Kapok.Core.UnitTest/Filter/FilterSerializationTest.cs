using Kapok.BusinessLayer;
using Kapok.Core.UnitTest.DataModel;
using System.Text.Json.Nodes;
using Xunit;

namespace Kapok.Core.UnitTest.Filter;

/// <summary>
/// End-to-end filter serialization, now via <see cref="FilterRuleCodec"/> (WP2b of
/// docs/plans/query-remoting-and-filter-model.md). This used to test the Bonsai/Nuqleon-based
/// <c>IFilterJsonConverter</c>, an expression-tree JSON (de)serializer with no type allowlist — the RCE
/// surface this codec replaces (finding 2.9). No expression tree is ever deserialized here or anywhere
/// else in this codebase now; <see cref="FilterRuleCodecTest"/> covers the codec itself in depth, this
/// covers the path an actual UI filter takes end to end.
/// </summary>
public class FilterSerializationTest
{
    [Fact]
    public void PropertyStaticFilterRoundTripsThroughTheCodecTest()
    {
        var filter = new PropertyStaticFilter(typeof(ToDoItem), nameof(ToDoItem.Description))
        {
            FilterValue = "ABC"
        };

        var node = ((IStructuredFilter)filter).ToFilterNode();
        Assert.NotNull(node);

        var json = FilterRuleCodec.Write(node!);
        var jsonString = json.ToJsonString();
        Assert.NotNull(jsonString);
        Assert.StartsWith("{\"Description\"", jsonString);

        var decodedNode = FilterRuleCodec.Read(JsonNode.Parse(jsonString)!, typeof(ToDoItem));
        var expression = FilterNodeCompiler.ToExpression<ToDoItem>(decodedNode).Compile();

        Assert.True(expression(new ToDoItem { Description = "ABC" }));
        Assert.False(expression(new ToDoItem { Description = "XYZ" }));
    }

    [Fact]
    public void FilterSetUserLayerRoundTripsThroughTheCodecTest()
    {
        var filterSet = new FilterSet<ToDoItem>();
        filterSet.UserLayer.Properties.Add(new PropertyStaticFilter<ToDoItem>(nameof(ToDoItem.Description))
        {
            FilterValue = "ABC"
        });

        var node = filterSet.ToFilterNode();
        Assert.NotNull(node);

        var jsonString = FilterRuleCodec.Write(node!).ToJsonString();

        var restoredFilterSet = new FilterSet<ToDoItem>();
        restoredFilterSet.ApplyUserLayer(FilterRuleCodec.Read<ToDoItem>(JsonNode.Parse(jsonString)!));

        var expression = restoredFilterSet.FilterExpression!.Compile();
        Assert.True(expression(new ToDoItem { Description = "ABC" }));
        Assert.False(expression(new ToDoItem { Description = "XYZ" }));
    }
}
