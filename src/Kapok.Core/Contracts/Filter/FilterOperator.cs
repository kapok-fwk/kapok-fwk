namespace Kapok.BusinessLayer;

/// <summary>
/// The vocabulary of operators a <see cref="IFilterNode"/> can be built from.
///
/// This is Kapok's own vocabulary. Wire keys follow the Directus filter-rule specification where a
/// natural equivalent exists, but the specification is a reference, not a constraint: every operator
/// here is emitted by at least one producer (the DSL parser today; a future LINQ translator later) and
/// compiled by <see cref="Kapok.BusinessLayer.FilterNodeCompiler"/>. Nothing is added for specification
/// parity alone, and an unknown operator on the wire is rejected, never ignored.
/// </summary>
public enum FilterOperator
{
    /// <summary>Equal to a scalar value.</summary>
    Eq,

    /// <summary>Not equal to a scalar value.</summary>
    Neq,

    /// <summary>Less than a scalar value.</summary>
    Lt,

    /// <summary>Less than or equal to a scalar value.</summary>
    Lte,

    /// <summary>Greater than a scalar value.</summary>
    Gt,

    /// <summary>Greater than or equal to a scalar value.</summary>
    Gte,

    /// <summary>Value is contained in an array of values.</summary>
    In,

    /// <summary>
    /// The value is boolean: <c>true</c> means "is null", <c>false</c> means "is not null".
    /// There is no separate "not null" operator.
    /// </summary>
    Null,

    /// <summary>
    /// The value is boolean: <c>true</c> means "is null or empty", <c>false</c> means
    /// "is not null and not empty". Applies to strings and collections.
    /// </summary>
    Empty,

    /// <summary>Case-insensitive substring match.</summary>
    IContains,

    /// <summary>Case-insensitive prefix match.</summary>
    IStartsWith,

    /// <summary>Case-insensitive suffix match.</summary>
    IEndsWith,

    /// <summary>Case-insensitive SQL-style wildcard match (<c>%</c>/<c>_</c>, <c>\</c> escape).</summary>
    ILike,

    /// <summary>Ordinal (case-sensitive) substring match.</summary>
    Contains,

    /// <summary>Ordinal (case-sensitive) prefix match.</summary>
    StartsWith,

    /// <summary>Ordinal (case-sensitive) suffix match.</summary>
    EndsWith,

    /// <summary>Ordinal (case-sensitive) SQL-style wildcard match.</summary>
    Like,

    /// <summary>Value is between two bounds (inclusive), given as a two-element array.</summary>
    Between,

    /// <summary>Logical AND of the children.</summary>
    And,

    /// <summary>Logical OR of the children.</summary>
    Or,

    /// <summary>Logical negation of the single child.</summary>
    Not
}
