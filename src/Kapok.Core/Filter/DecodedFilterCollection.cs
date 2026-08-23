using System.Linq.Expressions;

namespace Kapok.BusinessLayer;

/// <summary>
/// Wraps a decoded <see cref="IFilterNode"/> (from <see cref="FilterRuleCodec.Read"/>) so it can be
/// added as the <see cref="FilterLayer.User"/> layer of a <see cref="FilterSet{T}"/> — see
/// <see cref="FilterSet{T}.ApplyUserLayer"/>.
///
/// <see cref="FilterSet{T}.Add"/> requires a user-layer filter to implement
/// <see cref="IPropertyFilterCollection"/> (finding 2.6 of the query-remoting-and-filter-model plan;
/// deliberately not relaxed). <see cref="PropertyFilterCollection{T}"/> — the usual implementation — is a
/// flat AND-list of single-property filters, but a decoded wire document can be an arbitrary tree
/// (mixed AND/OR across different properties, negation), which does not decompose into that shape. This
/// class satisfies the same interface directly instead: it has no individual per-property filters to
/// expose (<see cref="Properties"/> is always empty), because the whole decoded node compiles as one
/// unit.
/// </summary>
public sealed class DecodedFilterCollection<T> : FilterBase<T>, IPropertyFilterCollection<T>, IStructuredFilter
    where T : class
{
    private IFilterNode? _node;

    public DecodedFilterCollection(IFilterNode node)
    {
        _node = node;
        FilterExpression = FilterNodeCompiler.ToExpression<T>(node);
    }

    public override Expression<Func<T, bool>>? FilterExpression { get; protected set; }

    /// <summary>
    /// Empties this filter in place (rather than throwing, like most of this class's other mutating
    /// members do) — <see cref="FilterSet{T}.ApplyUserLayer"/> relies on <see cref="FilterSet{T}.Clear(FilterLayer)"/>
    /// working on whatever the user layer currently holds, including a previously-applied decoded node.
    /// </summary>
    public override void Clear()
    {
        _node = null;
        FilterExpression = null;
        OnFilterChanged();
    }

    public ICollection<IPropertyFilter> Properties => Array.Empty<IPropertyFilter>();

    public void ReplacePropertyFilter(IPropertyFilter oldFilter, IPropertyFilter newFilter)
    {
        throw new NotSupportedException($"A {nameof(DecodedFilterCollection<T>)} has no individual property filters to replace.");
    }

    IFilterNode? IStructuredFilter.ToFilterNode() => _node;
}
