using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Kapok.BusinessLayer;

/// <summary>
/// Compiles the string-matching operators to <c>EF.Functions.Like</c> — the shape
/// <c>Kapok.BusinessLayer.FilterParsing.FilterExpressionParser</c> produced for a wildcard filter before
/// WP1b (docs/plans/query-remoting-and-filter-model.md), and the shape a filter node needs when it will
/// run against an EF Core repository.
///
/// <c>InMemoryFilterOperatorProvider</c> (in Kapok.Core) is the compile-time default now — this class is
/// reached only via <see cref="Kapok.Data.IFilterOperatorProviderSource"/> rewriting, from
/// <c>EFCoreRepository&lt;T&gt;</c>.
/// </summary>
public sealed class EfCoreFilterOperatorProvider : IFilterOperatorProvider
{
    public static readonly EfCoreFilterOperatorProvider Instance = new();

    private EfCoreFilterOperatorProvider()
    {
    }

    private static readonly MethodInfo LikeMethodInfo =
        typeof(DbFunctionsExtensions).GetMethod("Like", new[] { typeof(DbFunctions), typeof(string), typeof(string) })
        ?? throw new InvalidOperationException("Could not find the EF Core method DbFunctionsExtensions.Like.");

    public Expression Like(Expression property, Expression pattern, bool caseInsensitive)
    {
        // SQL LIKE is case-insensitive under the collations Kapok targets (SQL Server/SQLite default,
        // NOCASE) — there is no distinct ordinal implementation available through EF.Functions.Like.
        // See docs/filter-operators.md for the case-sensitivity mapping.
        if (pattern.NodeType == ExpressionType.Constant && pattern.Type == typeof(string))
        {
            var raw = (string?)((ConstantExpression)pattern).Value;
            pattern = Expression.Constant(TransformWildcardPatternToSqlLike(raw), typeof(string));
        }

        return Expression.Call(null, LikeMethodInfo, Expression.Constant(EF.Functions), property, pattern);
    }

    public Expression Contains(Expression property, Expression value, bool caseInsensitive) =>
        Expression.Call(property, StringContainsMethod, value);

    public Expression StartsWith(Expression property, Expression value, bool caseInsensitive) =>
        Expression.Call(property, StringStartsWithMethod, value);

    public Expression EndsWith(Expression property, Expression value, bool caseInsensitive) =>
        Expression.Call(property, StringEndsWithMethod, value);

    private static readonly MethodInfo StringContainsMethod =
        typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })!;

    private static readonly MethodInfo StringStartsWithMethod =
        typeof(string).GetMethod(nameof(string.StartsWith), new[] { typeof(string) })!;

    private static readonly MethodInfo StringEndsWithMethod =
        typeof(string).GetMethod(nameof(string.EndsWith), new[] { typeof(string) })!;

    /// <summary>
    /// Translates Kapok's own wildcard convention (<c>*</c> = any sequence, <c>?</c> = any single
    /// character, no escaping — see <see cref="IFilterOperatorProvider.Like"/>) into a T-SQL style LIKE
    /// pattern (<c>%</c>/<c>_</c>, with <c>[%]</c>/<c>[_]</c>/<c>[[]</c>/<c>[]]</c> escaping literal
    /// occurrences of those characters, or of a literal <c>*</c>/<c>?</c> in the original text).
    ///
    /// A self-contained copy of the same transform <c>Kapok.Core</c>'s internal
    /// <c>FilterParsing.ExpressionHelper.TransformLikeStringToSqlLike</c> already implements (and keeps
    /// testing directly) — duplicated rather than shared across the assembly boundary, since that method
    /// is internal to Kapok.Core and this is the only other place the same escaping is needed.
    /// </summary>
    private static string? TransformWildcardPatternToSqlLike(string? pattern)
    {
        if (string.IsNullOrEmpty(pattern))
            return pattern;

        var sqlLikeString = new StringBuilder();

        foreach (var c in pattern)
        {
            switch (c)
            {
                case '[':
                    sqlLikeString.Append("[[]");
                    break;
                case ']':
                    sqlLikeString.Append("[]]");
                    break;
                case '%':
                    sqlLikeString.Append("[%]");
                    break;
                case '_':
                    sqlLikeString.Append("[_]");
                    break;
                case '*':
                    sqlLikeString.Append('%');
                    break;
                case '?':
                    sqlLikeString.Append('_');
                    break;
                default:
                    sqlLikeString.Append(c);
                    break;
            }
        }

        return sqlLikeString.ToString();
    }
}
