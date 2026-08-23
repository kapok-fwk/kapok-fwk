namespace Kapok.BusinessLayer;

/// <summary>
/// A boolean composition of other filter nodes: <see cref="FilterOperator.And"/>,
/// <see cref="FilterOperator.Or"/> (any number of children) or <see cref="FilterOperator.Not"/>
/// (exactly one child).
/// </summary>
public interface ILogicalFilterNode : IFilterNode
{
    FilterOperator Operator { get; }

    IReadOnlyList<IFilterNode> Children { get; }
}
