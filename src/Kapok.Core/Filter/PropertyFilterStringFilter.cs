using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using System.Reflection;
using Kapok.BusinessLayer.FilterParsing;
using Kapok.Entity;

namespace Kapok.BusinessLayer;

public class PropertyFilterStringFilter : PropertyFilter, IPropertyFilterStringFilter, IStructuredFilter
{
    public PropertyFilterStringFilter(Type baseType, string propertyName)
        : base(baseType, propertyName)
    {
    }

    public PropertyFilterStringFilter(Type baseType, PropertyInfo propertyInfo)
        : base(baseType, propertyInfo)
    {
    }

    private string? _filterString;

    public string? FilterString
    {
        get => _filterString;
        set => SetValidateProperty(ref _filterString, value);
    }

    protected override void ValidatePropertyInternal(object? value, string? propertyName, ICollection<BusinessLayerMessage> validationErrors)
    {
        if (propertyName == nameof(FilterString))
        {
            BuildFilterExpression((string?)value, out ParseException? parseException);
            if (parseException != null)
            {
                validationErrors.Add(new BusinessLayerMessage(parseException.Message, MessageSeverity.Error));
            }
        }
    }

    private IFilterNode? _filterNode;

    private void BuildFilterExpression(string? expression, out ParseException? parseException)
    {
        _filterNode = null;

        // don't use an actual filter on nested data filtering
        if (Attribute.IsDefined(PropertyInfo, typeof(NestedDataFilterAttribute)))
        {
            FilterExpression = null;
            parseException = null;
            return;
        }

        // it does not make sense to filter on properties which are not in the database
        // TODO filtering on calculated members will be disabled with this exception
        if (Attribute.IsDefined(PropertyInfo, typeof(NotMappedAttribute)))
        {
            FilterExpression = null;
            parseException = null;
            return;
        }

        if (string.IsNullOrWhiteSpace(expression))
        {
            FilterExpression = null;
            parseException = null;
            return;
        }

        var parser = new FilterExpressionParser(BaseType, PropertyInfo.Name, expression,
            Thread.CurrentThread.CurrentUICulture // TODO: should be taken from the view domain
        );

        // FilterExpression is derived from the node, not parsed independently — one grammar, one
        // semantics (see FilterExpressionParser.Parse()).
        try
        {
            var node = parser.ParseToNode();
            FilterExpression = FilterNodeCompiler.ToExpression(node, BaseType, EfCoreFilterOperatorProvider.Instance);
            _filterNode = node;
            parseException = null;
        }
        catch (ParseException e)
        {
            parseException = e;
        }
    }

    public override void Clear()
    {
        FilterString = null;
    }

    IFilterNode? IStructuredFilter.ToFilterNode() => _filterNode;
}

public class PropertyFilterStringFilter<T> : PropertyFilter<T>, IPropertyFilterStringFilter<T>, IStructuredFilter
    where T : class
{
    public PropertyFilterStringFilter(string propertyName) : base(propertyName)
    {
    }

    public PropertyFilterStringFilter(PropertyInfo propertyInfo) : base(propertyInfo)
    {
    }

    private string? _filterString;

    public string? FilterString
    {
        get => _filterString;
        set => SetValidateProperty(ref _filterString, value);
    }

    protected override void ValidatePropertyInternal(object? value, string? propertyName, ICollection<BusinessLayerMessage> validationErrors)
    {
        if (propertyName == nameof(FilterString))
        {
            BuildFilterExpression((string?)value, out ParseException? parseException);
            if (parseException != null)
            {
                validationErrors.Add(new BusinessLayerMessage(parseException.Message, MessageSeverity.Error));
            }
        }
    }

    private IFilterNode? _filterNode;

    private void BuildFilterExpression(string? expression, out ParseException? parseException)
    {
        _filterNode = null;

        // don't use an actual filter on nested data filtering
        if (Attribute.IsDefined(PropertyInfo, typeof(NestedDataFilterAttribute)))
        {
            FilterExpression = null;
            parseException = null;
            return;
        }

        // it does not make sense to filter on properties which are not in the database
        // TODO filtering on calculated members will be disabled with this exception
        if (Attribute.IsDefined(PropertyInfo, typeof(NotMappedAttribute)))
        {
            FilterExpression = null;
            parseException = null;
            return;
        }

        if (string.IsNullOrWhiteSpace(expression))
        {
            FilterExpression = null;
            parseException = null;
            return;
        }

        var parser = new FilterExpressionParser(typeof(T), PropertyInfo.Name, expression,
            Thread.CurrentThread.CurrentUICulture // TODO: should be taken from the view domain
        );

        // FilterExpression is derived from the node, not parsed independently — one grammar, one
        // semantics (see FilterExpressionParser.Parse()).
        try
        {
            var node = parser.ParseToNode();
            FilterExpression = FilterNodeCompiler.ToExpression<T>(node, EfCoreFilterOperatorProvider.Instance);
            _filterNode = node;
            parseException = null;
        }
        catch (ParseException e)
        {
            // matches TryParse's contract, which the generic PropertyFilterStringFilter<T> always
            // applied unconditionally (unlike the non-generic PropertyFilterStringFilter above, which
            // only assigns FilterExpression on success) — preserved here rather than unified, since
            // unifying the two would be an unrelated behavioural change.
            FilterExpression = null;
            parseException = e;
        }
    }

    public override void Clear()
    {
        FilterString = null;
    }

    IFilterNode? IStructuredFilter.ToFilterNode() => _filterNode;
}