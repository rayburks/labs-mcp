using System.Text.Json;
using System.Text.Json.Serialization;

namespace LabsMcp.AzureResourcesServer.Models;

/// <summary>
/// Configuration options for the Azure Resources MCP server.
/// </summary>
public sealed class AzureResourcesOptions
{
    public const string SectionName = "AzureResources";

    /// <summary>Default number of results per page (1–200).</summary>
    public int DefaultLimit { get; set; } = 50;

    /// <summary>Maximum number of subscription IDs allowed in a single search call.</summary>
    public int MaxSubscriptions { get; set; } = 10;

    /// <summary>Maximum number of nodes in a filter tree.</summary>
    public int MaxFilterNodes { get; set; } = 30;

    /// <summary>
    /// Optional allow-list of subscription IDs. When non-empty, requests for
    /// subscriptions not in this list are rejected.
    /// </summary>
    public List<string> AllowedSubscriptions { get; set; } = [];
}

/// <summary>
/// Represents a single Azure resource as returned by Azure Resource Graph.
/// </summary>
public sealed class ResourceSummary
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("location")]
    public string Location { get; set; } = string.Empty;

    [JsonPropertyName("resourceGroup")]
    public string ResourceGroup { get; set; } = string.Empty;

    [JsonPropertyName("subscriptionId")]
    public string SubscriptionId { get; set; } = string.Empty;

    [JsonPropertyName("tags")]
    public Dictionary<string, string>? Tags { get; set; }

    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    [JsonPropertyName("sku")]
    public JsonElement? Sku { get; set; }
}

/// <summary>
/// Paged result from Azure Resource Graph.
/// </summary>
public sealed class ResourceSearchResult
{
    [JsonPropertyName("resources")]
    public List<ResourceSummary> Resources { get; set; } = [];

    [JsonPropertyName("skipToken")]
    public string? SkipToken { get; set; }

    [JsonPropertyName("totalCount")]
    public long? TotalCount { get; set; }
}

/// <summary>
/// Full Azure resource details as returned by the ARM REST API.
/// </summary>
public sealed class ResourceDetail
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("location")]
    public string? Location { get; set; }

    [JsonPropertyName("tags")]
    public Dictionary<string, string>? Tags { get; set; }

    [JsonPropertyName("properties")]
    public JsonElement? Properties { get; set; }

    [JsonPropertyName("identity")]
    public JsonElement? Identity { get; set; }

    [JsonPropertyName("sku")]
    public JsonElement? Sku { get; set; }

    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    [JsonPropertyName("managedBy")]
    public string? ManagedBy { get; set; }

    [JsonPropertyName("apiVersion")]
    public string? ApiVersion { get; set; }
}
