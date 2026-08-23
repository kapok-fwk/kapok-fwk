namespace Kapok.BusinessLayer;

/// <summary>
/// Implemented by filter classes that can express themselves as a <see cref="IFilterNode"/> — the
/// serializable value core consumed by <see cref="FilterRuleCodec"/>.
///
/// This is deliberately a separate interface rather than a member added to <see cref="IFilter"/>,
/// <see cref="IFilterSet"/> or <see cref="IPropertyFilter"/>: those interfaces have external
/// implementers outside this repository, so widening them would be a
/// breaking change for consumers this project does not control.
/// </summary>
public interface IStructuredFilter
{
    /// <summary>
    /// Returns the structured representation of this filter, or <c>null</c> if the filter is empty.
    /// </summary>
    /// <exception cref="NotSupportedException">
    /// Thrown when this filter's current content cannot be represented as a <see cref="IFilterNode"/>
    /// (e.g. a non-user-layer filter holding an arbitrary expression). Implementations must throw
    /// rather than best-effort convert what they can — a structured filter is either an exact
    /// representation of the filter or not available at all.
    /// </exception>
    IFilterNode? ToFilterNode();
}
