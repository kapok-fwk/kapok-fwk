using System.Reflection;
using System.Text.Json.Serialization;
using Kapok.BusinessLayer;

namespace Kapok.View;

/// <summary>
/// A class storing information about how to show a DataSet in a UI list.
/// </summary>
public class DataSetListView : IDataSetListView
{
    private Caption? _displayName;
    private Type? _entityType;

    /// <summary>
    /// The entity type presented in the view.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Is thrown when setting the declaring type and a property with name <see cref="Name"/> is not found in the type definition.  
    /// </exception>
    [JsonIgnore]
    public Type? EntityType
    {
        get
        {
            if (_entityType != null)
                return _entityType;

            if (Columns != null)
            {
                foreach (var column in Columns)
                {
                    if (column.DeclaringType != null)
                    {
                        _entityType = column.DeclaringType;
                        return _entityType;
                    }
                }
            }

            return null;
        }
        set
        {
            _entityType = value;

            if (value != null && Columns != null)
            {
                foreach (var column in Columns)
                {
                    column.DeclaringType ??= value;
                }
            }
        }
    }

    /// <summary>
    /// Internal name of the list view.
    ///
    /// This name is used to identify internal meta data for a list view
    /// (e.g. a custom sorting for a list for a specific user/user group).
    ///
    /// It is used as a fallback when property <c>DisplayName</c> is not defined. It is
    /// recommended to use <c>DisplayName</c> for a display name for a list view instead
    /// of this property because <c>DisplayName</c> supports localization.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Name shown to the user for the list view.
    /// </summary>
    public Caption? DisplayName
    {
        get => _displayName ?? new Caption { { Caption.EmptyLanguage, Name ?? ToString() } };
        set => _displayName = value;
    }

    /// <summary>
    /// INTERNAL. Used in WPF as command to select the DataSetListView as current ListView of e.g. a ListPage&lt;T&gt;.
    /// </summary>
    // not nice; necessary for toolbar menu select in WPF
    [JsonIgnore]
    public IAction? SelectAction { get; set; }

    /// <summary>
    /// The columns which shall be shown in the UI list.
    /// </summary>
    public List<ColumnPropertyView>? Columns { get; set; }

    /// <summary>
    /// The default sorting of the list. If not set, the primary key is used.
    /// When the entity has no primary key, no sorting is enforced which
    /// leaves the decision of the entity order to the data domain.
    ///
    /// In case of a data domain connected to a relational database the sorting
    /// could be randomly selected.
    /// </summary>
    [JsonIgnore]
    public PropertyInfo[]? SortBy { get; set; }

    /// <summary>
    /// The default sort direction of the list.
    ///
    /// When the <c>SortBy</c> property is defined and the sort
    /// direction is not explicitly defined ascending sorting is used.
    /// </summary>
    public SortDirection? SortDirection { get; set; }

    /// <summary>
    /// A standard filter to be added to the view.
    ///
    /// This is the entity-agnostic, serializable node representation (see
    /// docs/plans/query-remoting-and-filter-model.md), not a compiled expression: a
    /// <see cref="DataSetListView"/> is deserialized before the target entity type is known to it.
    /// <see cref="IFilterNode"/> is an interface (<see cref="ComparisonFilterNode"/>/
    /// <see cref="LogicalFilterNode"/> are the concrete records), which System.Text.Json's default
    /// reflection-based (de)serializer can't handle without a type discriminator it must never be given
    /// (see <see cref="FilterRuleCodec"/>'s own doc comment on why). <see cref="MetadataEngine"/>
    /// therefore reads/writes this field itself, via <see cref="FilterRuleCodec.Write"/>/
    /// <see cref="FilterRuleCodec.Read(System.Text.Json.Nodes.JsonNode,System.Type,int)"/> — this
    /// property is excluded from <see cref="DataSetListView"/>'s own JSON (de)serialization.
    /// </summary>
    [JsonIgnore]
    public IFilterNode? Filter { get; set; }

    public override string ToString()
    {
        return Name != null
            ? $"<{nameof(DataSetListView)} {Name}>"
            : $"<{nameof(DataSetListView)}>";
    }
}