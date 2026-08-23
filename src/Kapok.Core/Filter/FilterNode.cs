namespace Kapok.BusinessLayer;

/// <summary>
/// Immutable boolean composition of filter nodes. See <see cref="ILogicalFilterNode"/>.
/// </summary>
public sealed record LogicalFilterNode : ILogicalFilterNode
{
    public LogicalFilterNode(FilterOperator @operator, IReadOnlyList<IFilterNode> children)
    {
        if (@operator != FilterOperator.And && @operator != FilterOperator.Or && @operator != FilterOperator.Not)
            throw new ArgumentOutOfRangeException(nameof(@operator), @operator, "A logical filter node must use the And, Or or Not operator.");

        ArgumentNullException.ThrowIfNull(children);

        if (@operator == FilterOperator.Not && children.Count != 1)
            throw new ArgumentException("The Not operator requires exactly one child.", nameof(children));

        if (@operator != FilterOperator.Not && children.Count == 0)
            throw new ArgumentException("And/Or requires at least one child.", nameof(children));

        Operator = @operator;
        Children = children;
    }

    public LogicalFilterNode(FilterOperator @operator, params IFilterNode[] children)
        : this(@operator, (IReadOnlyList<IFilterNode>)children)
    {
    }

    public FilterOperator Operator { get; }

    public IReadOnlyList<IFilterNode> Children { get; }
}

/// <summary>
/// Immutable single-property comparison. See <see cref="IComparisonFilterNode"/>.
/// </summary>
public sealed record ComparisonFilterNode : IComparisonFilterNode
{
    public ComparisonFilterNode(string propertyPath, FilterOperator @operator, object? value = null, IReadOnlyList<object?>? values = null)
    {
        if (string.IsNullOrEmpty(propertyPath))
            throw new ArgumentException("The property path must not be empty.", nameof(propertyPath));

        switch (@operator)
        {
            case FilterOperator.And:
            case FilterOperator.Or:
            case FilterOperator.Not:
                throw new ArgumentOutOfRangeException(nameof(@operator), @operator, "A comparison filter node can not use a logical operator.");
            case FilterOperator.In:
                if (values == null)
                    throw new ArgumentException("The In operator requires the Values array.", nameof(values));
                break;
            case FilterOperator.Between:
                if (values == null || values.Count != 2)
                    throw new ArgumentException("The Between operator requires exactly two values.", nameof(values));
                break;
            case FilterOperator.Null:
            case FilterOperator.Empty:
                if (value is not bool)
                    throw new ArgumentException($"The {@operator} operator requires a boolean value.", nameof(value));
                break;
        }

        PropertyPath = propertyPath;
        Operator = @operator;
        Value = value;
        Values = values;
    }

    public string PropertyPath { get; }

    public FilterOperator Operator { get; }

    public object? Value { get; }

    public IReadOnlyList<object?>? Values { get; }
}
