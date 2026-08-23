namespace Kapok.BusinessLayer;

/// <summary>
/// Marker interface for a node in the serializable filter model.
///
/// A <see cref="IFilterNode"/> is the content of a filter, not an alternative to <see cref="IFilter"/>:
/// it is the immutable, transportable value core that <see cref="IStructuredFilter"/> implementations
/// derive their compiled <see cref="System.Linq.Expressions.Expression"/> from. The two implementations
/// are <see cref="ILogicalFilterNode"/> (boolean composition) and <see cref="IComparisonFilterNode"/>
/// (a single property comparison).
/// </summary>
public interface IFilterNode
{
}
