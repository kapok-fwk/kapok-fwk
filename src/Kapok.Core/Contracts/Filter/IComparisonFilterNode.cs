namespace Kapok.BusinessLayer;

/// <summary>
/// A single comparison against one property of the entity.
/// </summary>
public interface IComparisonFilterNode : IFilterNode
{
    /// <summary>
    /// The property path, e.g. <c>"Description"</c> or, for a navigation, <c>"Customer.Name"</c>.
    /// The path is resolved against the entity's CLR type; no type name ever travels with it.
    /// </summary>
    string PropertyPath { get; }

    FilterOperator Operator { get; }

    /// <summary>
    /// The scalar operand. Used by <see cref="FilterOperator.Eq"/>, <see cref="FilterOperator.Neq"/>,
    /// the relational operators, the string operators and <see cref="FilterOperator.Like"/>/
    /// <see cref="FilterOperator.ILike"/> (the pattern). For <see cref="FilterOperator.Null"/> and
    /// <see cref="FilterOperator.Empty"/> this is the boolean flag.
    /// </summary>
    object? Value { get; }

    /// <summary>
    /// The array operand. Used by <see cref="FilterOperator.In"/> (any length) and
    /// <see cref="FilterOperator.Between"/> (exactly two elements, lower and upper bound).
    /// </summary>
    IReadOnlyList<object?>? Values { get; }
}
