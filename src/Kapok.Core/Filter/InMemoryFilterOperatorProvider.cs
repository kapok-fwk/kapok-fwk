using System.Linq.Expressions;

namespace Kapok.BusinessLayer;

/// <summary>
/// Compiles the string-matching operators to calls into <see cref="FilterOperatorMethods"/> — plain
/// static methods with a real CLR body, so the resulting expression runs under LINQ-to-Objects
/// (in particular <c>InMemoryRepository&lt;T&gt;</c> / virtual entities). This is the provider a
/// freshly-decoded <see cref="IFilterNode"/> compiles with unless a query-provider-specific one
/// (e.g. the EF Core one) is supplied.
/// </summary>
public sealed class InMemoryFilterOperatorProvider : IFilterOperatorProvider
{
    public static readonly InMemoryFilterOperatorProvider Instance = new();

    private InMemoryFilterOperatorProvider()
    {
    }

    public Expression Like(Expression property, Expression pattern, bool caseInsensitive) =>
        Expression.Call(FilterOperatorMethods.LikeMethod, property, pattern, Expression.Constant(caseInsensitive));

    public Expression Contains(Expression property, Expression value, bool caseInsensitive) =>
        Expression.Call(FilterOperatorMethods.ContainsMethod, property, value, Expression.Constant(caseInsensitive));

    public Expression StartsWith(Expression property, Expression value, bool caseInsensitive) =>
        Expression.Call(FilterOperatorMethods.StartsWithMethod, property, value, Expression.Constant(caseInsensitive));

    public Expression EndsWith(Expression property, Expression value, bool caseInsensitive) =>
        Expression.Call(FilterOperatorMethods.EndsWithMethod, property, value, Expression.Constant(caseInsensitive));
}
