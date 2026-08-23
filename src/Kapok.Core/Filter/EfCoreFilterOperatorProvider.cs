using System.Linq.Expressions;
using System.Reflection;
using Kapok.BusinessLayer.FilterParsing;
using Microsoft.EntityFrameworkCore;

namespace Kapok.BusinessLayer;

/// <summary>
/// Compiles the string-matching operators to <c>EF.Functions.Like</c> — the shape
/// <see cref="FilterParsing.FilterExpressionParser"/> has always produced for a wildcard filter.
///
/// NOTE ON LOCATION: the plan (`docs/plans/query-remoting-and-filter-model.md`, §3.5) places this
/// class in `Kapok.Data.EntityFrameworkCore`. It lives here, in `Kapok.Core`, only for WP1, because
/// `Kapok.Core` still references `Microsoft.EntityFrameworkCore.Relational` at this stage (dropping
/// that reference is WP1b) and `FilterExpressionParser.Parse()` needs this exact provider as its
/// default so the existing printed-expression tests keep passing unchanged. WP1b physically moves this
/// file to `Kapok.Data.EntityFrameworkCore` in the same change that drops the package reference here
/// and flips `FilterNodeCompiler`'s default to <see cref="InMemoryFilterOperatorProvider"/>.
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
            pattern = Expression.Constant(ExpressionHelper.TransformLikeStringToSqlLike(raw), typeof(string));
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
}
