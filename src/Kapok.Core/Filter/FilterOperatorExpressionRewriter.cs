using System.Linq.Expressions;

namespace Kapok.BusinessLayer;

/// <summary>
/// Retargets the string-matching calls in an already-compiled filter expression — always compiled by
/// default against <see cref="InMemoryFilterOperatorProvider"/> (i.e. calls into
/// <see cref="FilterOperatorMethods"/>), since that is the one shape guaranteed to execute correctly
/// under LINQ-to-Objects — to whatever <see cref="IFilterOperatorProvider"/> a specific repository
/// actually needs (e.g. <c>EfCoreFilterOperatorProvider</c>, so the predicate translates to SQL instead
/// of running client-side).
///
/// This operates on the compiled <see cref="Expression"/>, not on a <see cref="IFilterNode"/>, because
/// most filter layers (system, application, …) are hand-written expressions with no node representation
/// at all — only the string-matching calls within them need to change per backend, wherever they came
/// from. Recognising <see cref="FilterOperatorMethods"/> calls specifically (rather than, say,
/// EF-Core-specific shapes) keeps this rewriter provider-agnostic in both directions: it works for any
/// target <see cref="IFilterOperatorProvider"/>, present or future.
/// </summary>
public static class FilterOperatorExpressionRewriter
{
    public static Expression<Func<T, bool>> Rewrite<T>(Expression<Func<T, bool>> expression, IFilterOperatorProvider targetProvider)
    {
        var visitor = new RewriteVisitor(targetProvider);
        return (Expression<Func<T, bool>>)visitor.Visit(expression);
    }

    /// <summary>
    /// Same as <see cref="Rewrite{T}"/> for a whole expression tree, e.g. a complete query.
    /// </summary>
    public static Expression Rewrite(Expression expression, IFilterOperatorProvider targetProvider) =>
        new RewriteVisitor(targetProvider).Visit(expression);

    private sealed class RewriteVisitor : ExpressionVisitor
    {
        private readonly IFilterOperatorProvider _target;

        public RewriteVisitor(IFilterOperatorProvider target)
        {
            _target = target;
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            // Only constant patterns and flags can be retargeted (that is all the filter compiler emits).
            // Anything else is left alone, so a query provider rejects it instead of matching differently.
            if (node.Method.DeclaringType != typeof(FilterOperatorMethods) ||
                node.Arguments[1] is not ConstantExpression || node.Arguments[2] is not ConstantExpression)
                return base.VisitMethodCall(node);

            if (node.Method == FilterOperatorMethods.LikeMethod)
                return Rebuild(node, _target.Like);
            if (node.Method == FilterOperatorMethods.ContainsMethod)
                return Rebuild(node, _target.Contains);
            if (node.Method == FilterOperatorMethods.StartsWithMethod)
                return Rebuild(node, _target.StartsWith);
            if (node.Method == FilterOperatorMethods.EndsWithMethod)
                return Rebuild(node, _target.EndsWith);

            return base.VisitMethodCall(node);
        }

        private Expression Rebuild(MethodCallExpression node, Func<Expression, Expression, bool, Expression> build)
        {
            var property = Visit(node.Arguments[0]);
            var value = Visit(node.Arguments[1]);
            var caseInsensitive = (bool)((ConstantExpression)node.Arguments[2]).Value!;
            return build(property, value, caseInsensitive);
        }
    }
}
