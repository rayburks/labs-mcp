using System.Text.Json.Serialization;

namespace LabsMcp.AzureResourcesServer.Models;

/// <summary>
/// Base class for all filter nodes in a simple query filter tree.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(AndFilter), "and")]
[JsonDerivedType(typeof(OrFilter), "or")]
[JsonDerivedType(typeof(NotFilter), "not")]
[JsonDerivedType(typeof(FieldFilter), "field")]
[JsonDerivedType(typeof(TagFilter), "tag")]
[JsonDerivedType(typeof(TypeInFilter), "typeIn")]
public abstract class FilterNode { }

/// <summary>
/// All child conditions must match (logical AND).
/// </summary>
public sealed class AndFilter : FilterNode
{
    [JsonPropertyName("conditions")]
    public List<FilterNode> Conditions { get; set; } = [];
}

/// <summary>
/// At least one child condition must match (logical OR).
/// </summary>
public sealed class OrFilter : FilterNode
{
    [JsonPropertyName("conditions")]
    public List<FilterNode> Conditions { get; set; } = [];
}

/// <summary>
/// The child condition must not match (logical NOT).
/// </summary>
public sealed class NotFilter : FilterNode
{
    [JsonPropertyName("condition")]
    public FilterNode Condition { get; set; } = null!;
}

/// <summary>
/// Matches a resource field against a value using the specified operator.
/// Supported fields: name, type, resourceGroup, location.
/// Supported operators: contains, eq, startsWith, endsWith.
/// </summary>
public sealed class FieldFilter : FilterNode
{
    [JsonPropertyName("field")]
    public string Field { get; set; } = string.Empty;

    [JsonPropertyName("operator")]
    public string Operator { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;
}

/// <summary>
/// Matches a resource tag key, and optionally a tag value.
/// When <see cref="Value"/> is null the filter checks that the tag key exists.
/// When <see cref="Exact"/> is true the value is compared case-insensitively for equality;
/// otherwise a case-insensitive substring match is used.
/// </summary>
public sealed class TagFilter : FilterNode
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public string? Value { get; set; }

    [JsonPropertyName("exact")]
    public bool Exact { get; set; }
}

/// <summary>
/// Matches resources whose type is one of the provided values (case-insensitive).
/// </summary>
public sealed class TypeInFilter : FilterNode
{
    [JsonPropertyName("types")]
    public List<string> Types { get; set; } = [];
}
