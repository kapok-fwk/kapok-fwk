using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Nodes;
using Kapok.BusinessLayer;
using Kapok.Entity;
using Xunit;

namespace Kapok.Core.UnitTest.Filter;

public class FilterRuleCodecTest
{
    private enum Status
    {
        Open,
        Closed
    }

    private class Customer
    {
        public string? Name { get; set; }
    }

    private class Item
    {
        public int Number { get; set; }
        public int? NullableNumber { get; set; }
        public string? Name { get; set; }
        public Status Status { get; set; }
        public byte[]? RowVersion { get; set; }
        public Guid Id { get; set; }
        public decimal Price { get; set; }

        [DataType(DataType.Date)]
        public DateTime DateOnly { get; set; }

        [DataType(DataType.DateTime)]
        public DateTime DateAndTime { get; set; }

        public DateTimeOffset TimestampOffset { get; set; }

        public Customer? Customer { get; set; }

        [NotMapped]
        public string? Calculated { get; set; }

        [NestedDataFilterAttribute]
        public string? NestedOnly { get; set; }
    }

    private static readonly Item[] Sample =
    {
        new() { Number = 1, NullableNumber = 1, Name = "Alpha", Status = Status.Open, Customer = new Customer { Name = "Acme" } },
        new() { Number = 2, NullableNumber = null, Name = "beta", Status = Status.Closed, Customer = new Customer { Name = "Globex" } },
        new() { Number = 3, NullableNumber = 3, Name = "Gamma", Status = Status.Open, Customer = null },
    };

    private static bool[] EvaluateAll(IFilterNode node)
    {
        var expr = FilterNodeCompiler.ToExpression<Item>(node).Compile();
        return Sample.Select(expr).ToArray();
    }

    private static void AssertRoundTripsSemanticaly(IFilterNode node)
    {
        var json = FilterRuleCodec.Write(node);
        var decoded = FilterRuleCodec.Read<Item>(json);

        Assert.Equal(EvaluateAll(node), EvaluateAll(decoded));
    }

    public static IEnumerable<object[]> RoundTripCases()
    {
        yield return new object[] { new ComparisonFilterNode("Number", FilterOperator.Eq, 2) };
        yield return new object[] { new ComparisonFilterNode("Number", FilterOperator.Neq, 2) };
        yield return new object[] { new ComparisonFilterNode("Number", FilterOperator.Gt, 1) };
        yield return new object[] { new ComparisonFilterNode("Number", FilterOperator.Gte, 1) };
        yield return new object[] { new ComparisonFilterNode("Number", FilterOperator.Lt, 3) };
        yield return new object[] { new ComparisonFilterNode("Number", FilterOperator.Lte, 3) };
        yield return new object[] { new ComparisonFilterNode("Number", FilterOperator.In, values: new object?[] { 1, 3 }) };
        yield return new object[] { new ComparisonFilterNode("Number", FilterOperator.Between, values: new object?[] { 1, 2 }) };
        yield return new object[] { new ComparisonFilterNode("NullableNumber", FilterOperator.Null, true) };
        yield return new object[] { new ComparisonFilterNode("NullableNumber", FilterOperator.Null, false) };
        yield return new object[] { new ComparisonFilterNode("Name", FilterOperator.Empty, false) };
        yield return new object[] { new ComparisonFilterNode("Name", FilterOperator.IContains, "ETA") };
        yield return new object[] { new ComparisonFilterNode("Name", FilterOperator.Contains, "eta") };
        yield return new object[] { new ComparisonFilterNode("Name", FilterOperator.IStartsWith, "al") };
        yield return new object[] { new ComparisonFilterNode("Name", FilterOperator.IEndsWith, "MA") };
        yield return new object[] { new ComparisonFilterNode("Name", FilterOperator.ILike, "A?pha") };
        yield return new object[] { new ComparisonFilterNode("Status", FilterOperator.Eq, Status.Closed) };
        yield return new object[]
        {
            new LogicalFilterNode(FilterOperator.And,
                new ComparisonFilterNode("Status", FilterOperator.Eq, Status.Open),
                new ComparisonFilterNode("Number", FilterOperator.Gt, 1))
        };
        yield return new object[]
        {
            new LogicalFilterNode(FilterOperator.Or,
                new ComparisonFilterNode("Number", FilterOperator.Eq, 1),
                new ComparisonFilterNode("Number", FilterOperator.Eq, 3))
        };
        yield return new object[]
        {
            new LogicalFilterNode(FilterOperator.Not, new ComparisonFilterNode("Status", FilterOperator.Eq, Status.Open))
        };
        yield return new object[]
        {
            // deep nesting of mixed operators
            new LogicalFilterNode(FilterOperator.Or,
                new LogicalFilterNode(FilterOperator.And,
                    new ComparisonFilterNode("Number", FilterOperator.Gte, 1),
                    new ComparisonFilterNode("Number", FilterOperator.Lte, 2)),
                new LogicalFilterNode(FilterOperator.Not,
                    new ComparisonFilterNode("Name", FilterOperator.IContains, "gamma")))
        };
    }

    [Theory]
    [MemberData(nameof(RoundTripCases))]
    public void RoundTripTest(IFilterNode node)
    {
        AssertRoundTripsSemanticaly(node);
    }

    [Fact]
    public void RoundTripTest_NavigationPath()
    {
        // a separate sample set with no null Customer — Sample[2].Customer is null, and a plain
        // property-path expression (x.Customer.Name) has no null-safe navigation, matching ordinary
        // LINQ-to-Objects/EF Core behaviour for an un-guarded navigation access.
        var withCustomers = Sample.Where(i => i.Customer != null).ToArray();
        var node = new ComparisonFilterNode("Customer.Name", FilterOperator.Eq, "Acme");

        var decoded = FilterRuleCodec.Read<Item>(FilterRuleCodec.Write(node));

        var expr1 = FilterNodeCompiler.ToExpression<Item>(node).Compile();
        var expr2 = FilterNodeCompiler.ToExpression<Item>(decoded).Compile();

        Assert.Equal(withCustomers.Select(expr1), withCustomers.Select(expr2));
    }

    // ---- Value conventions -----------------------------------------------------------------------

    [Fact]
    public void ByteArrayRoundTripsAsBase64Test()
    {
        var bytes = new byte[] { 1, 2, 3, 255, 0 };
        var node = new ComparisonFilterNode("RowVersion", FilterOperator.Eq, bytes);

        var json = FilterRuleCodec.Write(node);
        Assert.Equal(Convert.ToBase64String(bytes), json["RowVersion"]!["_eq"]!.GetValue<string>());

        var decoded = Assert.IsType<ComparisonFilterNode>(FilterRuleCodec.Read<Item>(json));
        Assert.Equal(bytes, decoded.Value);
    }

    [Fact]
    public void GuidRoundTripsAsDFormatTest()
    {
        var guid = Guid.NewGuid();
        var node = new ComparisonFilterNode("Id", FilterOperator.Eq, guid);

        var json = FilterRuleCodec.Write(node);
        Assert.Equal(guid.ToString("D"), json["Id"]!["_eq"]!.GetValue<string>());

        var decoded = Assert.IsType<ComparisonFilterNode>(FilterRuleCodec.Read<Item>(json));
        Assert.Equal(guid, decoded.Value);
    }

    [Fact]
    public void DecimalRoundTripsWithoutLossTest()
    {
        var value = 12345.6789012345m;
        var node = new ComparisonFilterNode("Price", FilterOperator.Eq, value);

        var decoded = Assert.IsType<ComparisonFilterNode>(FilterRuleCodec.Read<Item>(FilterRuleCodec.Write(node)));
        Assert.Equal(value, decoded.Value);
    }

    [Fact]
    public void EnumRoundTripsByClrMemberNameTest()
    {
        var node = new ComparisonFilterNode("Status", FilterOperator.Eq, Status.Closed);
        var json = FilterRuleCodec.Write(node);

        Assert.Equal(nameof(Status.Closed), json["Status"]!["_eq"]!.GetValue<string>());

        var decoded = Assert.IsType<ComparisonFilterNode>(FilterRuleCodec.Read<Item>(json));
        Assert.Equal(Status.Closed, decoded.Value);
    }

    [Fact]
    public void DateOnlyValuePreservesDataTypeDistinctionThroughRoundTripTest()
    {
        var dateOnly = new DateTime(2026, 3, 5, 0, 0, 0, DateTimeKind.Unspecified);
        var node = new ComparisonFilterNode("DateOnly", FilterOperator.Eq, dateOnly);

        var decoded = Assert.IsType<ComparisonFilterNode>(FilterRuleCodec.Read<Item>(FilterRuleCodec.Write(node)));
        Assert.Equal(dateOnly, decoded.Value);
        Assert.Equal(TimeSpan.Zero, ((DateTime)decoded.Value!).TimeOfDay);
    }

    [Fact]
    public void DateTimeValueRoundTripsWithFullPrecisionTest()
    {
        var value = new DateTime(2026, 3, 5, 13, 45, 30, 250, DateTimeKind.Utc);
        var node = new ComparisonFilterNode("DateAndTime", FilterOperator.Eq, value);

        var decoded = Assert.IsType<ComparisonFilterNode>(FilterRuleCodec.Read<Item>(FilterRuleCodec.Write(node)));
        Assert.Equal(value, decoded.Value);
        Assert.Equal(DateTimeKind.Utc, ((DateTime)decoded.Value!).Kind);
    }

    [Fact]
    public void DateTimeOffsetValueRoundTripsTest()
    {
        var value = new DateTimeOffset(2026, 3, 5, 13, 45, 30, TimeSpan.FromHours(2));
        var node = new ComparisonFilterNode("TimestampOffset", FilterOperator.Eq, value);

        var decoded = Assert.IsType<ComparisonFilterNode>(FilterRuleCodec.Read<Item>(FilterRuleCodec.Write(node)));
        Assert.Equal(value, decoded.Value);
    }

    // ---- Security ----------------------------------------------------------------------------------

    [Fact]
    public void UnknownPropertyIsRejectedTest()
    {
        var json = JsonNode.Parse(@"{""DoesNotExist"": {""_eq"": 1}}")!;
        Assert.Throws<FilterRuleCodecException>(() => FilterRuleCodec.Read<Item>(json));
    }

    [Fact]
    public void NotMappedPropertyIsRejectedTest()
    {
        var json = JsonNode.Parse(@"{""Calculated"": {""_eq"": ""x""}}")!;
        Assert.Throws<FilterRuleCodecException>(() => FilterRuleCodec.Read<Item>(json));
    }

    [Fact]
    public void NestedDataFilterPropertyIsRejectedTest()
    {
        var json = JsonNode.Parse(@"{""NestedOnly"": {""_eq"": ""x""}}")!;
        Assert.Throws<FilterRuleCodecException>(() => FilterRuleCodec.Read<Item>(json));
    }

    [Fact]
    public void UnknownEnumMemberIsRejectedAsCodecExceptionTest()
    {
        // e.g. a stored filter naming a member that has since been renamed; callers drop the filter on this
        var json = JsonNode.Parse(@"{""Status"": {""_eq"": ""Archived""}}")!;
        Assert.Throws<FilterRuleCodecException>(() => FilterRuleCodec.Read<Item>(json));
    }

    [Fact]
    public void UnknownOperatorIsRejectedTest()
    {
        var json = JsonNode.Parse(@"{""Number"": {""_equals"": 1}}")!;
        Assert.Throws<FilterRuleCodecException>(() => FilterRuleCodec.Read<Item>(json));
    }

    [Fact]
    public void DocumentWithAnExtraFieldAtTheNodeLevelIsRejectedTest()
    {
        // there is no type-name concept on the wire at all — an attacker can only ever smuggle extra
        // *keys*, and every node shape here requires exactly one key, so any extra key is rejected.
        var json = JsonNode.Parse(@"{""Number"": {""_eq"": 1}, ""$type"": ""System.Object""}")!;
        Assert.Throws<FilterRuleCodecException>(() => FilterRuleCodec.Read<Item>(json));
    }

    [Fact]
    public void DocumentWithAnExtraFieldInsideTheOperatorObjectIsRejectedTest()
    {
        var json = JsonNode.Parse(@"{""Number"": {""_eq"": 1, ""$type"": ""System.Object""}}")!;
        Assert.Throws<FilterRuleCodecException>(() => FilterRuleCodec.Read<Item>(json));
    }

    [Fact]
    public void NodeBudgetRejectsANestingBombTest()
    {
        // build { "_not": { "_not": { "_not": ... { "Number": {"_eq": 1} } ... } } }, 500 levels deep
        JsonObject node = new() { ["Number"] = new JsonObject { ["_eq"] = 1 } };
        for (int i = 0; i < 500; i++)
            node = new JsonObject { ["_not"] = node };

        Assert.Throws<FilterRuleCodecException>(() => FilterRuleCodec.Read<Item>(node, maxNodes: 256));
    }

    [Fact]
    public void ADecodedOrAtTheDocumentRootCanNotDisplaceTheSystemLayerTest()
    {
        var filterSet = new FilterSet<Item>();
        // system layer: only items belonging to a specific status may ever be seen
        filterSet.Add(i => i.Status == Status.Open, FilterLayer.System);

        // hostile user document: a tautological _or, trying to "OR its way out" of any AND-ed filter
        var hostileJson = JsonNode.Parse(@"{""_or"": [{""Number"": {""_eq"": 1}}, {""Number"": {""_neq"": 1}}]}")!;
        var hostileNode = FilterRuleCodec.Read<Item>(hostileJson);
        filterSet.ApplyUserLayer(hostileNode);

        var expression = filterSet.FilterExpression!.Compile();
        var results = Sample.Where(expression).ToArray();

        // the tautological OR matches every row, but the System layer AND must still exclude Closed rows.
        Assert.All(results, i => Assert.Equal(Status.Open, i.Status));
        Assert.DoesNotContain(results, i => i.Status == Status.Closed);
    }

    // ---- FilterSet<T> integration --------------------------------------------------------------------

    [Fact]
    public void ApplyUserLayerReplacesRatherThanMergesTest()
    {
        var filterSet = new FilterSet<Item>();
        filterSet.UserLayer.Properties.Add(new PropertyStaticFilter<Item>(nameof(Item.Number)) { FilterValue = 1 });

        var node = new ComparisonFilterNode(nameof(Item.Number), FilterOperator.Eq, 3);
        filterSet.ApplyUserLayer(node);

        var results = Sample.Where(filterSet.FilterExpression!.Compile()).ToArray();
        Assert.Single(results);
        Assert.Equal(3, results[0].Number);
    }

    [Fact]
    public void ApplyUserLayerWithNullClearsTheLayerTest()
    {
        var filterSet = new FilterSet<Item>();
        filterSet.ApplyUserLayer(new ComparisonFilterNode(nameof(Item.Number), FilterOperator.Eq, 1));
        filterSet.ApplyUserLayer(null);

        Assert.Equal(Sample.Length, Sample.Where(filterSet.FilterExpression?.Compile() ?? (_ => true)).Count());
    }

    [Fact]
    public void ToFilterNodeRoundTripsThroughFilterSetTest()
    {
        var filterSet = new FilterSet<Item>();
        filterSet.UserLayer.Properties.Add(new PropertyStaticFilter<Item>(nameof(Item.Number)) { FilterValue = 2 });

        var node = filterSet.ToFilterNode();
        Assert.NotNull(node);

        var json = FilterRuleCodec.Write(node!);
        var decoded = FilterRuleCodec.Read<Item>(json);

        var otherSet = new FilterSet<Item>();
        otherSet.ApplyUserLayer(decoded);

        Assert.Equal(
            Sample.Where(filterSet.FilterExpression!.Compile()).Select(i => i.Number),
            Sample.Where(otherSet.FilterExpression!.Compile()).Select(i => i.Number));
    }

    [Fact]
    public void ToFilterNodeIsNullWhenNoUserLayerTest()
    {
        var filterSet = new FilterSet<Item>();
        filterSet.Add(i => i.Status == Status.Open, FilterLayer.System);

        Assert.Null(filterSet.ToFilterNode());
    }
}
