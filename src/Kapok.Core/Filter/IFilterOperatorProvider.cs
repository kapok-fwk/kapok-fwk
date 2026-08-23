using System.Linq.Expressions;

namespace Kapok.BusinessLayer;

/// <summary>
/// Builds the <see cref="Expression"/> for the string-matching family of <see cref="FilterOperator"/>
/// values (<see cref="FilterOperator.Like"/>/<see cref="FilterOperator.ILike"/>,
/// <see cref="FilterOperator.Contains"/>/<see cref="FilterOperator.IContains"/>,
/// <see cref="FilterOperator.StartsWith"/>/<see cref="FilterOperator.IStartsWith"/>,
/// <see cref="FilterOperator.EndsWith"/>/<see cref="FilterOperator.IEndsWith"/>).
///
/// Every other operator in the vocabulary compiles identically under LINQ-to-Objects and any query
/// provider, so only this family needs to be pluggable per backend: <c>EF.Functions.Like</c> has no
/// in-memory implementation (it throws when a LINQ-to-Objects query enumerates it — the bug this
/// interface exists to fix), while an in-memory wildcard matcher is not translatable to SQL.
/// </summary>
public interface IFilterOperatorProvider
{
    /// <summary>
    /// SQL-style wildcard match. <paramref name="pattern"/> uses Kapok's DSL wildcard convention
    /// (<c>*</c> = any sequence, <c>?</c> = any single character, no escaping) — the same convention
    /// <see cref="FilterParsing.FilterExpressionParser"/> accepts from the user.
    /// </summary>
    Expression Like(Expression property, Expression pattern, bool caseInsensitive);

    Expression Contains(Expression property, Expression value, bool caseInsensitive);

    Expression StartsWith(Expression property, Expression value, bool caseInsensitive);

    Expression EndsWith(Expression property, Expression value, bool caseInsensitive);
}
