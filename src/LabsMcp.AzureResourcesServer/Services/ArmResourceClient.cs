using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;
using LabsMcp.AzureResourcesServer.Models;

namespace LabsMcp.AzureResourcesServer.Services;

/// <summary>
/// Fetches individual Azure resource details via the ARM REST API.
/// Caches provider API-version metadata to reduce round-trips.
/// </summary>
public sealed class ArmResourceClient
{
    private const string ArmBase = "https://management.azure.com";

    private readonly HttpClient _httpClient;
    private readonly AzureCredentialProvider _credentialProvider;
    private readonly ILogger<ArmResourceClient> _logger;

    // Cache: "{provider}/{resourceType}" → latest non-preview apiVersion
    private static readonly ConcurrentDictionary<string, string> ApiVersionCache = new(StringComparer.OrdinalIgnoreCase);

    // Static mapping for the most common provider/type combinations
    // so we avoid a round-trip on the first call.
    private static readonly Dictionary<string, string> WellKnownApiVersions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            { "microsoft.compute/virtualmachines", "2024-03-01" },
            { "microsoft.compute/disks", "2024-03-02" },
            { "microsoft.compute/snapshots", "2024-03-02" },
            { "microsoft.compute/availabilitysets", "2024-03-01" },
            { "microsoft.network/virtualnetworks", "2024-01-01" },
            { "microsoft.network/networksecuritygroups", "2024-01-01" },
            { "microsoft.network/publicipaddresses", "2024-01-01" },
            { "microsoft.network/networkinterfaces", "2024-01-01" },
            { "microsoft.network/loadbalancers", "2024-01-01" },
            { "microsoft.storage/storageaccounts", "2023-05-01" },
            { "microsoft.web/sites", "2023-12-01" },
            { "microsoft.web/serverfarms", "2023-12-01" },
            { "microsoft.keyvault/vaults", "2023-07-01" },
            { "microsoft.sql/servers", "2023-08-01-preview" },
            { "microsoft.sql/servers/databases", "2023-08-01-preview" },
            { "microsoft.containerservice/managedclusters", "2024-02-01" },
            { "microsoft.containerregistry/registries", "2023-11-01-preview" },
            { "microsoft.servicebus/namespaces", "2023-01-01-preview" },
            { "microsoft.eventhub/namespaces", "2024-01-01" },
            { "microsoft.documentdb/databaseaccounts", "2024-02-15-preview" },
            { "microsoft.insights/components", "2020-02-02" },
            { "microsoft.operationalinsights/workspaces", "2023-09-01" },
            { "microsoft.resources/resourcegroups", "2021-04-01" },
        };

    public ArmResourceClient(
        HttpClient httpClient,
        AzureCredentialProvider credentialProvider,
        ILogger<ArmResourceClient> logger)
    {
        _httpClient = httpClient;
        _credentialProvider = credentialProvider;
        _logger = logger;
    }

    /// <summary>
    /// Fetches details for a single Azure resource by its full resource ID.
    /// </summary>
    /// <param name="resourceId">
    /// Full ARM resource ID, e.g.
    /// /subscriptions/{subId}/resourceGroups/{rg}/providers/{provider}/{type}/{name}
    /// </param>
    /// <param name="apiVersion">
    /// Optional API version. When null the version is inferred from a built-in map
    /// or a provider metadata lookup.
    /// </param>
    public async Task<ResourceDetail> GetAsync(
        string resourceId,
        string? apiVersion,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
            throw new ArgumentException("resourceId must not be empty.", nameof(resourceId));

        // Normalise: the ID should start with '/'
        if (!resourceId.StartsWith('/'))
            resourceId = "/" + resourceId;

        string resolvedApiVersion = !string.IsNullOrWhiteSpace(apiVersion)
            ? apiVersion
            : await ResolveApiVersionAsync(resourceId, cancellationToken);

        string token = await _credentialProvider.GetTokenAsync(cancellationToken);
        string url = $"{ArmBase}{resourceId}?api-version={resolvedApiVersion}";

        _logger.LogDebug("ARM GET {Url}", url);

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await _httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            string errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("ARM GET returned {StatusCode} for resource {ResourceId}: {Body}",
                (int)response.StatusCode, resourceId, TruncateForLog(errorBody));
            throw new InvalidOperationException(
                $"ARM API error {(int)response.StatusCode}: {TruncateForLog(errorBody)}");
        }

        string responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        var detail = new ResourceDetail
        {
            Id = GetString(root, "id"),
            Name = GetString(root, "name"),
            Type = GetString(root, "type"),
            Location = TryGetString(root, "location"),
            Kind = TryGetString(root, "kind"),
            ManagedBy = TryGetString(root, "managedBy"),
            ApiVersion = resolvedApiVersion
        };

        if (root.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Object)
        {
            detail.Tags = tagsEl.EnumerateObject()
                .ToDictionary(p => p.Name, p => p.Value.GetString() ?? string.Empty);
        }

        if (root.TryGetProperty("properties", out var propsEl) && propsEl.ValueKind != JsonValueKind.Null)
            detail.Properties = propsEl.Clone();

        if (root.TryGetProperty("identity", out var identityEl) && identityEl.ValueKind != JsonValueKind.Null)
            detail.Identity = identityEl.Clone();

        if (root.TryGetProperty("sku", out var skuEl) && skuEl.ValueKind != JsonValueKind.Null)
            detail.Sku = skuEl.Clone();

        return detail;
    }

    /// <summary>
    /// Resolves the API version for a resource ID using the well-known map first,
    /// then falling back to a provider metadata lookup with caching.
    /// </summary>
    private async Task<string> ResolveApiVersionAsync(string resourceId, CancellationToken cancellationToken)
    {
        // Parse provider and resource type from the resource ID
        // Format: /subscriptions/{sub}/resourceGroups/{rg}/providers/{provider}/{type}/{name}[/{subType}/{subName}]
        (string? provider, string? resourceType) = ParseProviderAndType(resourceId);

        if (provider == null || resourceType == null)
        {
            _logger.LogWarning("Could not parse provider/type from resource ID {ResourceId}; using fallback api-version", resourceId);
            return "2021-04-01";
        }

        string key = $"{provider}/{resourceType}";

        if (WellKnownApiVersions.TryGetValue(key, out string? known))
            return known;

        if (ApiVersionCache.TryGetValue(key, out string? cached))
            return cached;

        string resolved = await LookupApiVersionFromProviderAsync(resourceId, provider, resourceType, cancellationToken);
        ApiVersionCache[key] = resolved;
        return resolved;
    }

    private async Task<string> LookupApiVersionFromProviderAsync(
        string resourceId,
        string provider,
        string resourceType,
        CancellationToken cancellationToken)
    {
        // Extract subscriptionId from the resource ID
        string? subscriptionId = ExtractSubscriptionId(resourceId);
        if (subscriptionId is null)
            return "2021-04-01";

        string token = await _credentialProvider.GetTokenAsync(cancellationToken);
        string url = $"{ArmBase}/subscriptions/{subscriptionId}/providers/{provider}?api-version=2021-04-01";

        _logger.LogDebug("Looking up provider metadata: GET {Url}", url);

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Provider metadata lookup failed for {Provider}/{ResourceType} (HTTP {Status}); using fallback",
                provider, resourceType, (int)response.StatusCode);
            return "2021-04-01";
        }

        string body = await response.Content.ReadAsStringAsync(cancellationToken);
        var doc = JsonDocument.Parse(body);

        if (!doc.RootElement.TryGetProperty("resourceTypes", out var resourceTypes))
            return "2021-04-01";

        foreach (var rt in resourceTypes.EnumerateArray())
        {
            string? rtName = TryGetString(rt, "resourceType");
            if (!string.Equals(rtName, resourceType, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!rt.TryGetProperty("apiVersions", out var versions))
                continue;

            // Pick the latest non-preview version; fall back to latest overall
            string? latestStable = null;
            string? latestAny = null;

            foreach (var v in versions.EnumerateArray())
            {
                string? ver = v.GetString();
                if (ver is null) continue;
                latestAny ??= ver;
                if (!ver.Contains("preview", StringComparison.OrdinalIgnoreCase))
                    latestStable ??= ver;
            }

            return latestStable ?? latestAny ?? "2021-04-01";
        }

        return "2021-04-01";
    }

    /// <summary>Parses the provider namespace and resource type from an ARM resource ID.</summary>
    private static (string? Provider, string? ResourceType) ParseProviderAndType(string resourceId)
    {
        var segments = resourceId.Split('/', StringSplitOptions.RemoveEmptyEntries);
        int providersIndex = Array.FindIndex(segments, s => s.Equals("providers", StringComparison.OrdinalIgnoreCase));
        if (providersIndex < 0 || providersIndex + 2 >= segments.Length)
            return (null, null);

        string provider = segments[providersIndex + 1];
        string resourceType = segments[providersIndex + 2];
        return (provider, resourceType);
    }

    private static string? ExtractSubscriptionId(string resourceId)
    {
        var segments = resourceId.Split('/', StringSplitOptions.RemoveEmptyEntries);
        int subIndex = Array.FindIndex(segments, s => s.Equals("subscriptions", StringComparison.OrdinalIgnoreCase));
        return subIndex >= 0 && subIndex + 1 < segments.Length ? segments[subIndex + 1] : null;
    }

    private static string GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var val) ? val.GetString() ?? string.Empty : string.Empty;

    private static string? TryGetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var val) ? val.GetString() : null;

    private static string TruncateForLog(string s, int maxLength = 500) =>
        s.Length <= maxLength ? s : s[..maxLength] + "…";
}
