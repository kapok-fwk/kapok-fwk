using System.Linq.Expressions;
using System.Reflection;

namespace Kapok.BusinessLayer;

/// <summary>
/// Compiles a <see cref="IFilterNode"/> into an <see cref="Expression"/>. This is the single place the
/// full <see cref="FilterOperator"/> vocabulary (§3.2 of the query-remoting-and-filter-model plan) is
/// understood — every operator that can appear in a node, from any producer (the DSL parser today, a
/// decoded <see cref="FilterRuleCodec"/> document, or a future LINQ translator), goes through here.
///
/// Only the string-matching operators need a backend-specific <see cref="IFilterOperatorProvider"/>;
/// everything else compiles identically everywhere. When none is supplied, <see cref="InMemoryFilterOperatorProvider"/>
/// is used — the one shape guaranteed to execute correctly under LINQ-to-Objects, which makes it the
/// safe default for a node whose eventual query provider is not yet known (e.g. a freshly-decoded
/// document).
/// </summary>
public static class FilterNodeCompiler
{
    public static Expression<Func<T, bool>> ToExpression<T>(IFilterNode node, IFilterOperatorProvider? operatorProvider = null)
    {
        var lambda = ToExpression(node, typeof(T), operatorProvider);
        return (Expression<Func<T, bool>>)lambda;
    }

    public static LambdaExpression ToExpression(IFilterNode node, Type entityType, IFilterOperatorProvider? operatorProvider = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(entityType);

        var provider = operatorProvider ?? InMemoryFilterOperatorProvider.Instance;
        // string.Empty, not a real name: matches every other filter-expression parameter in this
        // codebase (PropertyFilter, PropertyStaticFilter, FilterExpressionParser's _root), which keeps
        // a compiled node's printed shape identical to a hand-written filter expression's.
        var parameter = Expression.Parameter(entityType, string.Empty);
        var body = Build(node, entityType, parameter, provider);
        return Expression.Lambda(body, parameter);
    }

    private static Expression Build(IFilterNode node, Type entityType, ParameterExpression parameter, IFilterOperatorProvider provider)
    {
        return node switch
        {
            ILogicalFilterNode logical => BuildLogical(logical, entityType, parameter, provider),
            IComparisonFilterNode comparison => BuildComparison(comparison, entityType, parameter, provider),
            _ => throw new NotSupportedException($"Unsupported filter node type '{node.GetType().FullName}'.")
        };
    }

    private static Expression BuildLogical(ILogicalFilterNode node, Type entityType, ParameterExpression parameter, IFilterOperatorProvider provider)
    {
        switch (node.Operator)
        {
            case FilterOperator.Not:
                return Expression.Not(Build(node.Children[0], entityType, parameter, provider));
            case FilterOperator.And:
                return node.Children
                    .Select(c => Build(c, entityType, parameter, provider))
                    .Aggregate(Expression.AndAlso);
            case FilterOperator.Or:
                return node.Children
                    .Select(c => Build(c, entityType, parameter, provider))
                    .Aggregate(Expression.OrElse);
            default:
                throw new NotSupportedException($"The operator '{node.Operator}' is not a supported logical operator.");
        }
    }

    private static Expression BuildComparison(IComparisonFilterNode node, Type entityType, ParameterExpression parameter, IFilterOperatorProvider provider)
    {
        var property = ResolvePropertyPath(entityType, parameter, node.PropertyPath, out var propertyType);

        switch (node.Operator)
        {
            case FilterOperator.Eq:
                return Expression.Equal(property, ToConstant(node.Value, propertyType));
            case FilterOperator.Neq:
                return Expression.NotEqual(property, ToConstant(node.Value, propertyType));
            case FilterOperator.Lt:
            case FilterOperator.Lte:
            case FilterOperator.Gt:
            case FilterOperator.Gte:
                return BuildRelational(node.Operator, property, ToConstant(node.Value, propertyType));
            case FilterOperator.In:
                return BuildIn(property, propertyType, node.Values ?? throw MissingValues(node));
            case FilterOperator.Between:
                return BuildBetween(node, property, propertyType);
            case FilterOperator.Null:
                return BuildNull(property, propertyType, (bool)(node.Value ?? throw MissingValue(node)));
            case FilterOperator.Empty:
                return BuildEmpty(property, propertyType, (bool)(node.Value ?? throw MissingValue(node)));
            case FilterOperator.IContains:
                return provider.Contains(property, ToConstant(node.Value, typeof(string)), caseInsensitive: true);
            case FilterOperator.Contains:
                return provider.Contains(property, ToConstant(node.Value, typeof(string)), caseInsensitive: false);
            case FilterOperator.IStartsWith:
                return provider.StartsWith(property, ToConstant(node.Value, typeof(string)), caseInsensitive: true);
            case FilterOperator.StartsWith:
                return provider.StartsWith(property, ToConstant(node.Value, typeof(string)), caseInsensitive: false);
            case FilterOperator.IEndsWith:
                return provider.EndsWith(property, ToConstant(node.Value, typeof(string)), caseInsensitive: true);
            case FilterOperator.EndsWith:
                return provider.EndsWith(property, ToConstant(node.Value, typeof(string)), caseInsensitive: false);
            case FilterOperator.ILike:
                return provider.Like(property, ToConstant(node.Value, typeof(string)), caseInsensitive: true);
            case FilterOperator.Like:
                return provider.Like(property, ToConstant(node.Value, typeof(string)), caseInsensitive: false);
            default:
                throw new NotSupportedException($"The operator '{node.Operator}' is not a supported comparison operator.");
        }
    }

    private static Expression ResolvePropertyPath(Type entityType, Expression root, string propertyPath, out Type propertyType)
    {
        Expression current = root;
        Type currentType = entityType;

        foreach (var segment in propertyPath.Split('.'))
        {
            var propertyInfo = currentType.GetProperty(segment, BindingFlags.Instance | BindingFlags.Public)
                ?? throw new NotSupportedException(
                    $"Property '{segment}' (from path '{propertyPath}') was not found on type '{currentType.FullName}'.");

            current = Expression.Property(current, propertyInfo);
            currentType = propertyInfo.PropertyType;
        }

        propertyType = currentType;
        return current;
    }

    private static Expression ToConstant(object? value, Type targetType)
    {
        if (value == null)
            return Expression.Constant(null, targetType);

        if (targetType.IsInstanceOfType(value) || (Nullable.GetUnderlyingType(targetType) ?? targetType).IsInstanceOfType(value))
            return Expression.Constant(value, targetType);

        var underlyingType = Nullable.GetUnderlyingType(targetType) ?? targetType;

        if (underlyingType.IsEnum)
        {
            var enumValue = value is string enumText ? Enum.Parse(underlyingType, enumText, ignoreCase: true) : Enum.ToObject(underlyingType, value);
            return Expression.Constant(enumValue, targetType);
        }

        try
        {
            var converted = Convert.ChangeType(value, underlyingType, System.Globalization.CultureInfo.InvariantCulture);
            return Expression.Constant(converted, targetType);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            throw new NotSupportedException(
                $"The value '{value}' (type '{value.GetType().FullName}') can not be converted to '{targetType.FullName}'.", ex);
        }
    }

    private static Expression BuildRelational(FilterOperator op, Expression left, Expression right)
    {
        if (left.Type == typeof(string))
        {
            var compareMethod = typeof(string).GetMethod(nameof(string.Compare), new[] { typeof(string), typeof(string) })!;
            var compareCall = Expression.Call(compareMethod, left, right);
            var zero = Expression.Constant(0);
            return op switch
            {
                FilterOperator.Lt => Expression.LessThan(compareCall, zero),
                FilterOperator.Lte => Expression.LessThanOrEqual(compareCall, zero),
                FilterOperator.Gt => Expression.GreaterThan(compareCall, zero),
                FilterOperator.Gte => Expression.GreaterThanOrEqual(compareCall, zero),
                _ => throw new ArgumentOutOfRangeException(nameof(op), op, null)
            };
        }

        var leftUnderlying = Nullable.GetUnderlyingType(left.Type) ?? left.Type;
        var rightUnderlying = Nullable.GetUnderlyingType(right.Type) ?? right.Type;
        if (leftUnderlying.IsEnum || rightUnderlying.IsEnum)
        {
            if (leftUnderlying.IsEnum) left = Expression.Convert(left, Enum.GetUnderlyingType(leftUnderlying));
            if (rightUnderlying.IsEnum) right = Expression.Convert(right, Enum.GetUnderlyingType(rightUnderlying));
        }

        return op switch
        {
            FilterOperator.Lt => Expression.LessThan(left, right),
            FilterOperator.Lte => Expression.LessThanOrEqual(left, right),
            FilterOperator.Gt => Expression.GreaterThan(left, right),
            FilterOperator.Gte => Expression.GreaterThanOrEqual(left, right),
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, null)
        };
    }

    private static Expression BuildIn(Expression property, Type propertyType, IReadOnlyList<object?> values)
    {
        var array = Array.CreateInstance(propertyType, values.Count);
        for (int i = 0; i < values.Count; i++)
        {
            var constant = ToConstant(values[i], propertyType);
            array.SetValue(((ConstantExpression)constant).Value, i);
        }

        var containsMethod = typeof(Enumerable).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2)
            .MakeGenericMethod(propertyType);

        return Expression.Call(containsMethod, Expression.Constant(array), property);
    }

    private static Expression BuildBetween(IComparisonFilterNode node, Expression property, Type propertyType)
    {
        var values = node.Values ?? throw MissingValues(node);
        if (values.Count != 2)
            throw new NotSupportedException($"The Between operator on '{node.PropertyPath}' requires exactly two values.");

        var lower = BuildRelational(FilterOperator.Gte, property, ToConstant(values[0], propertyType));
        var upper = BuildRelational(FilterOperator.Lte, property, ToConstant(values[1], propertyType));
        return Expression.AndAlso(lower, upper);
    }

    private static Expression BuildNull(Expression property, Type propertyType, bool isNull)
    {
        var nullConstant = Expression.Constant(null, propertyType);
        return isNull ? Expression.Equal(property, nullConstant) : Expression.NotEqual(property, nullConstant);
    }

    private static Expression BuildEmpty(Expression property, Type propertyType, bool isEmpty)
    {
        if (propertyType == typeof(string))
        {
            var isNullOrEmpty = typeof(string).GetMethod(nameof(string.IsNullOrEmpty), new[] { typeof(string) })!;
            var call = Expression.Call(isNullOrEmpty, property);
            return isEmpty ? call : Expression.Not(call);
        }

        var enumerableInterface = propertyType.GetInterfaces().Prepend(propertyType)
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));

        if (enumerableInterface != null)
        {
            var elementType = enumerableInterface.GetGenericArguments()[0];
            var anyMethod = typeof(Enumerable).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == nameof(Enumerable.Any) && m.GetParameters().Length == 1)
                .MakeGenericMethod(elementType);

            var isNull = Expression.Equal(property, Expression.Constant(null, propertyType));
            var hasNoElements = Expression.Not(Expression.Call(anyMethod, property));
            var isNullOrNoElements = Expression.OrElse(isNull, hasNoElements);
            return isEmpty ? isNullOrNoElements : Expression.Not(isNullOrNoElements);
        }

        throw new NotSupportedException($"The Empty operator is not supported for property type '{propertyType.FullName}'.");
    }

    private static Exception MissingValue(IComparisonFilterNode node) =>
        new NotSupportedException($"The operator '{node.Operator}' on '{node.PropertyPath}' requires a value.");

    private static Exception MissingValues(IComparisonFilterNode node) =>
        new NotSupportedException($"The operator '{node.Operator}' on '{node.PropertyPath}' requires an array of values.");
}
