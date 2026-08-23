using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace Kapok.BusinessLayer;

/// <summary>
/// Rewrites the string-matching calls a filter's expression tree was compiled with (by default: the
/// <see cref="EfCoreFilterOperatorProvider"/> shape — <c>EF.Functions.Like</c> plus plain
/// <c>string.Contains</c>/<c>StartsWith</c>/<c>EndsWith</c>) into the shape a target
/// <see cref="IFilterOperatorProvider"/> needs.
///
/// Only <see cref="InMemoryFilterOperatorProvider"/> is a meaningfully different target today: rewriting
/// into it is what lets <c>EntityService&lt;T&gt;</c> apply a filter built for the (still EF-Core-default)
/// compile-time shape against an <c>InMemoryRepository&lt;T&gt;</c> — i.e. a virtual entity — without it
/// throwing on enumeration (finding 2.1). This operates on the already-compiled expression, not on a
/// <see cref="IFilterNode"/>, because most filter layers (system, application, …) are hand-written
/// expressions with no node representation at all; only the string-matching calls within them need to
/// change per backend.
/// </summary>
internal static class FilterOperatorExpressionRewriter
{
    private static readonly MethodInfo EfLikeMethod =
        typeof(DbFunctionsExtensions).GetMethod("Like", new[] { typeof(DbFunctions), typeof(string), typeof(string) })!;

    private static readonly MethodInfo StringContainsMethod =
        typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })!;

    private static readonly MethodInfo StringStartsWithMethod =
        typeof(string).GetMethod(nameof(string.StartsWith), new[] { typeof(string) })!;

    private static readonly MethodInfo StringEndsWithMethod =
        typeof(string).GetMethod(nameof(string.EndsWith), new[] { typeof(string) })!;

    public static Expression<Func<T, bool>> ToInMemory<T>(Expression<Func<T, bool>> expression)
    {
        var visitor = new ToInMemoryVisitor();
        return (Expression<Func<T, bool>>)visitor.Visit(expression);
    }

    private sealed class ToInMemoryVisitor : ExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method == EfLikeMethod)
            {
                // args: (DbFunctions, matchExpression, sqlPattern)
                var property = Visit(node.Arguments[1]);
                var pattern = Visit(node.Arguments[2]);
                return Expression.Call(FilterOperatorMethods.SqlLikeMethod, property, pattern, Expression.Constant(true));
            }

            if (node.Method == StringContainsMethod)
                return BuildInMemoryCall(FilterOperatorMethods.ContainsMethod, node);

            if (node.Method == StringStartsWithMethod)
                return BuildInMemoryCall(FilterOperatorMethods.StartsWithMethod, node);

            if (node.Method == StringEndsWithMethod)
                return BuildInMemoryCall(FilterOperatorMethods.EndsWithMethod, node);

            return base.VisitMethodCall(node);
        }

        private Expression BuildInMemoryCall(MethodInfo target, MethodCallExpression node)
        {
            var instance = Visit(node.Object)!;
            var argument = Visit(node.Arguments[0]);
            // EfCoreFilterOperatorProvider only emits the plain (collation-dependent, effectively
            // case-insensitive under Kapok's target databases) overload — see docs/filter-operators.md.
            return Expression.Call(target, instance, argument, Expression.Constant(true));
        }
    }
}
