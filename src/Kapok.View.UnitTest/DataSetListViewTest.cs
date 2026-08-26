using System.Collections.Generic;
using System.Text.Json;
using Kapok.BusinessLayer;
using Xunit;

namespace Kapok.View.UnitTest;

public class DataSetListViewTest
{
    [Fact]
    public void SerializeTest()
    {
        var listView = new DataSetListView
        {
            Name = "Standard",
            DisplayName = new Caption
            {
                {"en-US", "Standard"},
            },
            Columns = new List<ColumnPropertyView>
            {
                new(nameof(SampleEntity.Id)),
                new(nameof(SampleEntity.Name)),
            },
            Filter = new ComparisonFilterNode(nameof(SampleEntity.Name), FilterOperator.IStartsWith, "Jack")
        };

        listView.EntityType = typeof(SampleEntity);

        var jsonString = JsonSerializer.Serialize(listView, new JsonSerializerOptions
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault,
        });

        Assert.NotNull(jsonString);
        // Filter is [JsonIgnore]d on DataSetListView itself — the plain serializer never writes it.
        Assert.DoesNotContain("\"Filter\"", jsonString);
    }

    [Fact]
    public void DeserializeTest()
    {
        string jsonString = @"{""Name"":""Standard"",""DisplayName"":[{""Key"":""en-US"",""Value"":""Standard""}],""Columns"":[{""Name"":""Id""},{""Name"":""Name""}],""Filter"":{""Name"":{""_istarts_with"":""Jack""}}}";

        var engine = new MetadataEngine();
        var listView = engine.DeserializeDataSetListView(jsonString, typeof(SampleEntity));

        Assert.NotNull(listView);
        Assert.Equal("Standard", listView!.Name);
        Assert.NotNull(listView.DisplayName);
        Assert.Equal("Standard", listView.DisplayName["en-US"]);
        Assert.NotNull(listView.Columns);
        Assert.NotEmpty(listView.Columns);
        Assert.Null(listView.SortDirection);
        Assert.NotNull(listView.Filter);

        var node = Assert.IsType<ComparisonFilterNode>(listView.Filter);
        Assert.Equal(FilterOperator.IStartsWith, node.Operator);
        Assert.Equal("Jack", node.Value);
    }

    /// <summary>
    /// WP2b acceptance (docs/plans/query-remoting-and-filter-model.md): a stored payload from before
    /// FilterRuleCodec existed — a Bonsai/Nuqleon-serialized expression tree, embedding assembly names
    /// and versions (finding 2.9) — degrades to a filterless view with a logged warning, instead of
    /// throwing and taking the rest of the page's list views down with it. This is a real (trimmed)
    /// example of what such a payload looked like, from before the Bonsai reader was deleted.
    /// </summary>
    [Fact]
    public void DeserializeTest_LegacyBonsaiPayloadDegradesToFilterlessViewTest()
    {
        string legacyJsonString = @"{""Name"":""Standard"",""DisplayName"":[{""Key"":""en-US"",""Value"":""Standard""}],""Columns"":[{""Name"":""Id""},{""Name"":""Name""}],""SortDirection"":null,""Filter"":{""Context"":{""Members"":[[""P"",0,""Name"",[],1],[""M"",1,""StartsWith"",[1],2]],""Types"":[[""::"",""Kapok.View.UnitTest.SampleEntity"",0],[""::"",""System.String"",1],[""::"",""System.Boolean"",1],[""::"",""System.Func`2"",1],[""<>"",3,[0,2]]],""Assemblies"":[""Kapok.View.UnitTest, Version=1.0.0.0, Culture=neutral, PublicKeyToken=fb21470c71926024"",""System.Private.CoreLib, Version=6.0.0.0, Culture=neutral, PublicKeyToken=7cec85d7bea7798e""],""Version"":""0.9.0.0""},""Expression"":[""=>"",4,["".()"",1,[""."",0,[""$"",0,0]],[["":"",""Jack"",1]]],[[0,""e""]]]}}";

        var engine = new MetadataEngine();
        var listView = engine.DeserializeDataSetListView(legacyJsonString, typeof(SampleEntity));

        Assert.NotNull(listView);
        Assert.Equal("Standard", listView!.Name);
        Assert.NotNull(listView.Columns);
        Assert.NotEmpty(listView.Columns);
        // the filter is dropped, not the rest of the view, and nothing throws.
        Assert.Null(listView.Filter);
    }

    [Fact]
    public void DeserializeTest_UnparseableJsonReturnsNullInsteadOfThrowingTest()
    {
        var engine = new MetadataEngine();
        var listView = engine.DeserializeDataSetListView("not json at all {{{", typeof(SampleEntity));

        Assert.Null(listView);
    }
}
