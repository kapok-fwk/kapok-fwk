using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kapok.BusinessLayer;

/// <summary>
/// Encodes/decodes <see cref="IFilterNode"/> to/from JSON — the wire vocabulary documented in
/// docs/filter-operators.md. <see cref="System.Text.Json"/> only, no expression tree is ever involved.
///
/// <b>Read is entity-model driven, never type-name driven.</b> A property path is resolved by walking
/// <paramref name="entityType"/>'s own reflected properties — the caller supplies the entity type as a
/// trusted, compile-time-known value; the document itself never carries a type name anywhere, so there
/// is no polymorphic-deserialization surface (the class of bug that made the old Bonsai-based
/// <c>IFilterJsonConverter</c> an RCE — see finding 2.9 of the query-remoting-and-filter-model plan). JSON
/// scalars are converted to the resolved property's CLR type; <c>[NotMapped]</c> (which
/// <c>NestedDataFilterAttribute</c> derives from) and unresolvable property paths are rejected outright.
///
/// NOTE ON THE READ SIGNATURE: the plan (§4, WP2) specifies <c>Read(JsonNode, IEntityModel)</c>. That
/// does not typecheck against what actually exists: <c>IEntityModel</c>/<c>IEntityProperty</c> have no
/// name-keyed or path-based property lookup and expose no <see cref="PropertyInfo"/>, CLR type, or
/// attribute information at all (verified by reading <c>Kapok.Core/Entity/Model/</c> — every other
/// property-driven filter consumer in this codebase, e.g. <see cref="Kapok.BusinessLayer.PropertyFilter"/>
/// and <c>FilterParsing.FilterExpressionParser</c>, already resolves properties via plain reflection on
/// the CLR type for the same reason). <c>Read</c> below does the same, taking the entity's <see cref="Type"/>
/// directly — the property that actually matters for security (no type name ever comes from the
/// document) holds regardless of which lookup mechanism resolves the path.
/// </summary>
public static class FilterRuleCodec
{
    private const int DefaultMaxNodes = 256;

    private static readonly IReadOnlyDictionary<FilterOperator, string> OperatorToWireKey = new Dictionary<FilterOperator, string>
    {
        [FilterOperator.Eq] = "_eq",
        [FilterOperator.Neq] = "_neq",
        [FilterOperator.Lt] = "_lt",
        [FilterOperator.Lte] = "_lte",
        [FilterOperator.Gt] = "_gt",
        [FilterOperator.Gte] = "_gte",
        [FilterOperator.In] = "_in",
        [FilterOperator.Null] = "_null",
        [FilterOperator.Empty] = "_empty",
        [FilterOperator.IContains] = "_icontains",
        [FilterOperator.IStartsWith] = "_istarts_with",
        [FilterOperator.IEndsWith] = "_iends_with",
        [FilterOperator.ILike] = "_ilike",
        [FilterOperator.Contains] = "_contains",
        [FilterOperator.StartsWith] = "_starts_with",
        [FilterOperator.EndsWith] = "_ends_with",
        [FilterOperator.Like] = "_like",
        [FilterOperator.Between] = "_between",
        [FilterOperator.And] = "_and",
        [FilterOperator.Or] = "_or",
        [FilterOperator.Not] = "_not",
    };

    private static readonly IReadOnlyDictionary<string, FilterOperator> WireKeyToOperator =
        OperatorToWireKey.ToDictionary(p => p.Value, p => p.Key);

    // ---- Write -------------------------------------------------------------------------------------

    public static JsonNode Write(IFilterNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        return node switch
        {
            ILogicalFilterNode logical => WriteLogical(logical),
            IComparisonFilterNode comparison => WriteComparison(comparison),
            _ => throw new NotSupportedException($"Unsupported filter node type '{node.GetType().FullName}'.")
        };
    }

    private static JsonNode WriteLogical(ILogicalFilterNode node)
    {
        var key = OperatorToWireKey[node.Operator];

        if (node.Operator == FilterOperator.Not)
            return new JsonObject { [key] = Write(node.Children[0]) };

        var array = new JsonArray();
        foreach (var child in node.Children)
            array.Add(Write(child));
        return new JsonObject { [key] = array };
    }

    private static JsonNode WriteComparison(IComparisonFilterNode node)
    {
        var opKey = OperatorToWireKey[node.Operator];

        JsonNode? valueNode = node.Operator switch
        {
            FilterOperator.In or FilterOperator.Between => WriteArray(node.Values!),
            FilterOperator.Null or FilterOperator.Empty => JsonValue.Create((bool)node.Value!),
            _ => WriteScalar(node.Value)
        };

        return new JsonObject
        {
            [node.PropertyPath] = new JsonObject { [opKey] = valueNode }
        };
    }

    private static JsonArray WriteArray(IReadOnlyList<object?> values)
    {
        var array = new JsonArray();
        foreach (var value in values)
            array.Add(WriteScalar(value));
        return array;
    }

    private static JsonNode? WriteScalar(object? value)
    {
        return value switch
        {
            null => null,
            byte[] bytes => JsonValue.Create(Convert.ToBase64String(bytes)),
            Guid guid => JsonValue.Create(guid.ToString("D", CultureInfo.InvariantCulture)),
            DateTimeOffset dto => JsonValue.Create(dto.ToString("O", CultureInfo.InvariantCulture)),
            DateTime dt => JsonValue.Create(dt.ToString("O", CultureInfo.InvariantCulture)),
            Enum e => JsonValue.Create(e.ToString()),
            bool b => JsonValue.Create(b),
            string s => JsonValue.Create(s),
            byte v => JsonValue.Create(v),
            sbyte v => JsonValue.Create(v),
            short v => JsonValue.Create(v),
            ushort v => JsonValue.Create(v),
            int v => JsonValue.Create(v),
            uint v => JsonValue.Create(v),
            long v => JsonValue.Create(v),
            ulong v => JsonValue.Create(v),
            float v => JsonValue.Create(v),
            double v => JsonValue.Create(v),
            decimal v => JsonValue.Create(v),
            _ => throw new NotSupportedException($"Filter values of type '{value.GetType().FullName}' are not supported.")
        };
    }

    // ---- Read --------------------------------------------------------------------------------------

    public static IFilterNode Read<T>(JsonNode document, int maxNodes = DefaultMaxNodes) =>
        Read(document, typeof(T), maxNodes);

    public static IFilterNode Read(JsonNode document, Type entityType, int maxNodes = DefaultMaxNodes)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entityType);

        int nodeCount = 0;
        return ReadNode(document, entityType, maxNodes, ref nodeCount);
    }

    private static IFilterNode ReadNode(JsonNode? node, Type entityType, int maxNodes, ref int nodeCount)
    {
        if (++nodeCount > maxNodes)
            throw new FilterRuleCodecException($"The filter document exceeds the node budget of {maxNodes}.");

        if (node is not JsonObject obj)
            throw new FilterRuleCodecException("A filter node must be a JSON object.");

        if (obj.Count != 1)
            throw new FilterRuleCodecException("A filter node must have exactly one key.");

        var pair = obj.First();
        var key = pair.Key;
        var valueNode = pair.Value;

        if (key == "_and" || key == "_or")
        {
            if (valueNode is not JsonArray array)
                throw new FilterRuleCodecException($"'{key}' requires an array of filter objects.");

            var children = new List<IFilterNode>(array.Count);
            foreach (var child in array)
                children.Add(ReadNode(child, entityType, maxNodes, ref nodeCount));

            if (children.Count == 0)
                throw new FilterRuleCodecException($"'{key}' requires at least one filter object.");

            return new LogicalFilterNode(key == "_and" ? FilterOperator.And : FilterOperator.Or, children);
        }

        if (key == "_not")
        {
            var child = ReadNode(valueNode, entityType, maxNodes, ref nodeCount);
            return new LogicalFilterNode(FilterOperator.Not, child);
        }

        if (key.StartsWith('_'))
            throw new FilterRuleCodecException($"Unknown filter key '{key}'.");

        return ReadComparison(key, valueNode, entityType);
    }

    private static IComparisonFilterNode ReadComparison(string propertyPath, JsonNode? operatorObjectNode, Type entityType)
    {
        if (operatorObjectNode is not JsonObject operatorObject || operatorObject.Count != 1)
            throw new FilterRuleCodecException($"The filter for '{propertyPath}' must be an object with exactly one operator key.");

        var pair = operatorObject.First();
        var opKey = pair.Key;
        var valueNode = pair.Value;

        if (!WireKeyToOperator.TryGetValue(opKey, out var op))
            throw new FilterRuleCodecException($"Unknown filter operator '{opKey}'.");

        // Resolve — and validate — the property path against the entity's own reflected properties
        // before doing anything else with the operator, so a [NotMapped]/unknown property is rejected
        // regardless of which operator was used against it.
        var propertyType = ResolvePropertyForRead(entityType, propertyPath).PropertyType;

        switch (op)
        {
            case FilterOperator.Null:
            case FilterOperator.Empty:
                return new ComparisonFilterNode(propertyPath, op, ReadBoolean(valueNode, propertyPath, opKey));
            case FilterOperator.In:
                return new ComparisonFilterNode(propertyPath, op, values: ReadArray(valueNode, propertyType, propertyPath, opKey));
            case FilterOperator.Between:
            {
                var values = ReadArray(valueNode, propertyType, propertyPath, opKey);
                if (values.Count != 2)
                    throw new FilterRuleCodecException($"'{opKey}' on '{propertyPath}' requires exactly two values.");
                return new ComparisonFilterNode(propertyPath, op, values: values);
            }
            case FilterOperator.IContains:
            case FilterOperator.Contains:
            case FilterOperator.IStartsWith:
            case FilterOperator.StartsWith:
            case FilterOperator.IEndsWith:
            case FilterOperator.EndsWith:
            case FilterOperator.ILike:
            case FilterOperator.Like:
                // the string-matching family always carries a string operand, regardless of the
                // property's own CLR type (a string pattern is matched against ToString() territory
                // only for string properties in practice, but the wire value itself is always text).
                return new ComparisonFilterNode(propertyPath, op, ReadScalar(valueNode, typeof(string), propertyPath, opKey));
            default:
                return new ComparisonFilterNode(propertyPath, op, ReadScalar(valueNode, propertyType, propertyPath, opKey));
        }
    }

    private static PropertyInfo ResolvePropertyForRead(Type entityType, string propertyPath)
    {
        Type currentType = entityType;
        PropertyInfo? propertyInfo = null;

        foreach (var segment in propertyPath.Split('.'))
        {
            propertyInfo = currentType.GetProperty(segment, BindingFlags.Instance | BindingFlags.Public);

            if (propertyInfo == null)
                throw new FilterRuleCodecException($"Unknown property '{segment}' (from path '{propertyPath}') on type '{currentType.FullName}'.");

            // NestedDataFilterAttribute derives from NotMappedAttribute (see Kapok.Entity), so this
            // single check rejects both: a genuinely unmapped/calculated property, and a property that
            // is deliberately excluded from real filtering.
            if (Attribute.IsDefined(propertyInfo, typeof(NotMappedAttribute)))
                throw new FilterRuleCodecException($"Property '{propertyPath}' is not mapped and can not be used in a filter.");

            currentType = propertyInfo.PropertyType;
        }

        return propertyInfo!;
    }

    private static bool ReadBoolean(JsonNode? valueNode, string propertyPath, string opKey)
    {
        try
        {
            return GetElement(valueNode, propertyPath, opKey).GetBoolean();
        }
        catch (InvalidOperationException ex)
        {
            throw new FilterRuleCodecException($"'{opKey}' on '{propertyPath}' requires a boolean value.", ex);
        }
    }

    private static IReadOnlyList<object?> ReadArray(JsonNode? node, Type elementType, string propertyPath, string opKey)
    {
        if (node is not JsonArray array)
            throw new FilterRuleCodecException($"'{opKey}' on '{propertyPath}' requires an array of values.");

        var result = new List<object?>(array.Count);
        foreach (var item in array)
            result.Add(ReadScalar(item, elementType, propertyPath, opKey));
        return result;
    }

    private static object? ReadScalar(JsonNode? valueNode, Type targetType, string propertyPath, string opKey)
    {
        if (valueNode == null)
            return null;

        var element = GetElement(valueNode, propertyPath, opKey);

        try
        {
            return ReadScalar(element, targetType);
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or OverflowException
                                       or ArgumentException or NotSupportedException)
        {
            throw new FilterRuleCodecException($"The value for '{opKey}' on '{propertyPath}' can not be read as '{targetType.FullName}'.", ex);
        }
    }

    private static JsonElement GetElement(JsonNode? node, string propertyPath, string opKey)
    {
        if (node == null)
            throw new FilterRuleCodecException($"'{opKey}' on '{propertyPath}' requires a value.");

        // A JsonValue built via JsonValue.Create(...) (as Write does) is backed by the typed CLR value
        // directly, not by a JsonElement — GetValue<JsonElement>() only works for a node that came from
        // JsonNode.Parse. Round-tripping through the text form gives one JsonElement-producing path
        // that works uniformly for both, at the cost of a small, filter-document-sized string built here.
        try
        {
            using var document = JsonDocument.Parse(node.ToJsonString());
            return document.RootElement.Clone();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            throw new FilterRuleCodecException($"'{opKey}' on '{propertyPath}' has a malformed value.", ex);
        }
    }

    private static object ReadScalar(JsonElement element, Type targetType)
    {
        var underlyingType = Nullable.GetUnderlyingType(targetType) ?? targetType;

        if (underlyingType == typeof(byte[]))
            return Convert.FromBase64String(element.GetString() ?? throw new FormatException("Expected a base64 string."));
        if (underlyingType == typeof(Guid))
            return Guid.Parse(element.GetString() ?? throw new FormatException("Expected a Guid string."));
        if (underlyingType == typeof(DateTimeOffset))
            return DateTimeOffset.Parse(element.GetString() ?? throw new FormatException("Expected a date/time string."),
                CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        if (underlyingType == typeof(DateTime))
            return DateTime.Parse(element.GetString() ?? throw new FormatException("Expected a date/time string."),
                CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        if (underlyingType.IsEnum)
            return Enum.Parse(underlyingType, element.GetString() ?? throw new FormatException("Expected an enum member name."));
        if (underlyingType == typeof(bool))
            return element.GetBoolean();
        if (underlyingType == typeof(string))
            return element.GetString() ?? throw new FormatException("Expected a string.");
        if (underlyingType == typeof(byte))
            return element.GetByte();
        if (underlyingType == typeof(sbyte))
            return element.GetSByte();
        if (underlyingType == typeof(short))
            return element.GetInt16();
        if (underlyingType == typeof(ushort))
            return element.GetUInt16();
        if (underlyingType == typeof(int))
            return element.GetInt32();
        if (underlyingType == typeof(uint))
            return element.GetUInt32();
        if (underlyingType == typeof(long))
            return element.GetInt64();
        if (underlyingType == typeof(ulong))
            return element.GetUInt64();
        if (underlyingType == typeof(float))
            return element.GetSingle();
        if (underlyingType == typeof(double))
            return element.GetDouble();
        if (underlyingType == typeof(decimal))
            return element.GetDecimal();

        throw new NotSupportedException($"Filter values of type '{targetType.FullName}' are not supported.");
    }
}
