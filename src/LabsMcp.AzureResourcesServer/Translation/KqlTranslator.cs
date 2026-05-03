using System.Text;
using LabsMcp.AzureResourcesServer.Models;

namespace LabsMcp.AzureResourcesServer.Translation;

/// <summary>
/// Translates a <see cref="FilterNode"/> tree into an Azure Resource Graph KQL predicate
/// and provides server-side validation of the filter.
/// </summary>
public static class KqlTranslator
{
    private static readonly HashSet<string> AllowedFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "name", "type", "resourceGroup", "location"
    };

    private static readonly HashSet<string> AllowedOperators = new(StringComparer.OrdinalIgnoreCase)
    {
        "contains", "eq", "startsWith", "endsWith"
    };

    /// <summary>
    /// Validates and translates a filter tree into a KQL predicate string.
    /// Returns <c>null</c> when <paramref name="filter"/> is <c>null</c> (no filtering).
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when the filter is invalid.</exception>
    public static string? Translate(FilterNode? filter, int maxNodes)
    {
        if (filter is null) return null;

        int nodeCount = 0;
        return TranslateNode(filter, ref nodeCount, maxNodes);
    }

    private static string TranslateNode(FilterNode node, ref int nodeCount, int maxNodes)
    {
        nodeCount++;
        if (nodeCount > maxNodes)
            throw new ArgumentException($"Filter tree exceeds maximum allowed nodes ({maxNodes}).");

        return node switch
        {
            AndFilter and => TranslateAnd(and, ref nodeCount, maxNodes),
            OrFilter or => TranslateOr(or, ref nodeCount, maxNodes),
            NotFilter not => TranslateNot(not, ref nodeCount, maxNodes),
            FieldFilter field => TranslateField(field),
            TagFilter tag => TranslateTag(tag),
            TypeInFilter typeIn => TranslateTypeIn(typeIn),
            _ => throw new ArgumentException($"Unknown filter node type: {node.GetType().Name}")
        };
    }

    private static string TranslateAnd(AndFilter filter, ref int nodeCount, int maxNodes)
    {
        if (filter.Conditions == null || filter.Conditions.Count == 0)
            throw new ArgumentException("AND filter must have at least one condition.");

        if (filter.Conditions.Count == 1)
            return TranslateNode(filter.Conditions[0], ref nodeCount, maxNodes);

        var parts = new List<string>(filter.Conditions.Count);
        foreach (var c in filter.Conditions)
            parts.Add($"({TranslateNode(c, ref nodeCount, maxNodes)})");

        return string.Join(" and ", parts);
    }

    private static string TranslateOr(OrFilter filter, ref int nodeCount, int maxNodes)
    {
        if (filter.Conditions == null || filter.Conditions.Count == 0)
            throw new ArgumentException("OR filter must have at least one condition.");

        if (filter.Conditions.Count == 1)
            return TranslateNode(filter.Conditions[0], ref nodeCount, maxNodes);

        var parts = new List<string>(filter.Conditions.Count);
        foreach (var c in filter.Conditions)
            parts.Add($"({TranslateNode(c, ref nodeCount, maxNodes)})");

        return string.Join(" or ", parts);
    }

    private static string TranslateNot(NotFilter filter, ref int nodeCount, int maxNodes)
    {
        if (filter.Condition is null)
            throw new ArgumentException("NOT filter must have a condition.");

        return $"not ({TranslateNode(filter.Condition, ref nodeCount, maxNodes)})";
    }

    private static string TranslateField(FieldFilter filter)
    {
        if (string.IsNullOrWhiteSpace(filter.Field))
            throw new ArgumentException("Field filter must specify a field name.");
        if (!AllowedFields.Contains(filter.Field))
            throw new ArgumentException($"Field '{filter.Field}' is not allowed. Allowed fields: {string.Join(", ", AllowedFields)}.");
        if (string.IsNullOrWhiteSpace(filter.Operator))
            throw new ArgumentException("Field filter must specify an operator.");
        if (!AllowedOperators.Contains(filter.Operator))
            throw new ArgumentException($"Operator '{filter.Operator}' is not allowed. Allowed operators: {string.Join(", ", AllowedOperators)}.");
        if (filter.Value is null)
            throw new ArgumentException("Field filter must specify a value.");

        string kqlField = MapFieldName(filter.Field);
        string escapedValue = EscapeKqlString(filter.Value);

        return filter.Operator.ToLowerInvariant() switch
        {
            "contains" => $"{kqlField} contains \"{escapedValue}\"",
            "eq" => $"{kqlField} =~ \"{escapedValue}\"",
            "startswith" => $"{kqlField} startswith \"{escapedValue}\"",
            "endswith" => $"{kqlField} endswith \"{escapedValue}\"",
            _ => throw new ArgumentException($"Unknown operator: {filter.Operator}")
        };
    }

    private static string TranslateTag(TagFilter filter)
    {
        if (string.IsNullOrWhiteSpace(filter.Key))
            throw new ArgumentException("Tag filter must specify a key.");

        string escapedKey = EscapeKqlString(filter.Key);

        if (filter.Value is null)
        {
            // Tag key exists check
            return $"isnotnull(tags[\"{escapedKey}\"])";
        }

        string escapedValue = EscapeKqlString(filter.Value);

        if (filter.Exact)
        {
            // Case-insensitive exact match
            return $"tags[\"{escapedKey}\"] =~ \"{escapedValue}\"";
        }
        else
        {
            // Case-insensitive contains
            return $"tags[\"{escapedKey}\"] contains \"{escapedValue}\"";
        }
    }

    private static string TranslateTypeIn(TypeInFilter filter)
    {
        if (filter.Types == null || filter.Types.Count == 0)
            throw new ArgumentException("TypeIn filter must have at least one type.");

        var escapedTypes = filter.Types.Select(t => $"\"{EscapeKqlString(t)}\"");
        return $"type in~ ({string.Join(", ", escapedTypes)})";
    }

    /// <summary>
    /// Maps the logical field name to the KQL column name used in Azure Resource Graph.
    /// </summary>
    private static string MapFieldName(string field) => field.ToLowerInvariant() switch
    {
        "name" => "name",
        "type" => "type",
        "resourcegroup" => "resourceGroup",
        "location" => "location",
        _ => field
    };

    /// <summary>
    /// Escapes a value for safe embedding in a KQL double-quoted string literal.
    /// </summary>
    public static string EscapeKqlString(string value)
    {
        // In KQL, backslash and double-quote must be escaped inside double-quoted strings.
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    /// <summary>
    /// Builds the full KQL query for Azure Resource Graph.
    /// </summary>
    public static string BuildQuery(FilterNode? filter, int limit, string? skipToken, int maxFilterNodes)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Resources");

        string? predicate = Translate(filter, maxFilterNodes);
        if (!string.IsNullOrEmpty(predicate))
        {
            sb.AppendLine($"| where {predicate}");
        }

        sb.AppendLine("| project id, name, type, location, resourceGroup, subscriptionId, tags, kind, sku");
        sb.AppendLine("| order by name asc");
        sb.Append($"| limit {limit}");

        return sb.ToString();
    }
}
