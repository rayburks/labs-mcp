using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using LabsMcp.AzureResourcesServer.Models;
using LabsMcp.AzureResourcesServer.Translation;

namespace LabsMcp.AzureResourcesServer.Services;

/// <summary>
/// Executes queries against the Azure Resource Graph REST API.
/// </summary>
public sealed class ResourceGraphClient
{
    private const string ResourceGraphEndpoint =
        "https://management.azure.com/providers/Microsoft.ResourceGraph/resources?api-version=2021-03-01";

    private readonly HttpClient _httpClient;
    private readonly AzureCredentialProvider _credentialProvider;
    private readonly ILogger<ResourceGraphClient> _logger;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public ResourceGraphClient(
        HttpClient httpClient,
        AzureCredentialProvider credentialProvider,
        ILogger<ResourceGraphClient> logger)
    {
        _httpClient = httpClient;
        _credentialProvider = credentialProvider;
        _logger = logger;
    }

    /// <summary>
    /// Executes a resource search using Azure Resource Graph.
    /// </summary>
    public async Task<ResourceSearchResult> SearchAsync(
        IEnumerable<string> subscriptionIds,
        FilterNode? filter,
        int limit,
        string? skipToken,
        int maxFilterNodes,
        CancellationToken cancellationToken)
    {
        string kql = KqlTranslator.BuildQuery(filter, limit, skipToken, maxFilterNodes);
        _logger.LogDebug("Executing Resource Graph query:\n{Query}", kql);

        string token = await _credentialProvider.GetTokenAsync(cancellationToken);

        var requestBody = new JsonObject
        {
            ["subscriptions"] = new JsonArray(subscriptionIds.Select(id => JsonValue.Create(id)).ToArray()),
            ["query"] = kql,
            ["options"] = new JsonObject
            {
                ["$top"] = limit,
                ["resultFormat"] = "objectArray"
            }
        };

        if (!string.IsNullOrEmpty(skipToken))
        {
            requestBody["options"]!["$skipToken"] = skipToken;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, ResourceGraphEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = new StringContent(
            requestBody.ToJsonString(),
            System.Text.Encoding.UTF8,
            "application/json");

        using var response = await _httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            string errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Resource Graph API returned {StatusCode}: {Body}",
                (int)response.StatusCode, errorBody);
            throw new InvalidOperationException(
                $"Resource Graph API error {(int)response.StatusCode}: {TruncateForLog(errorBody)}");
        }

        string responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        var jsonDoc = JsonDocument.Parse(responseBody);
        var root = jsonDoc.RootElement;

        var result = new ResourceSearchResult();

        if (root.TryGetProperty("$skipToken", out var skipTokenEl))
            result.SkipToken = skipTokenEl.GetString();

        if (root.TryGetProperty("totalRecords", out var totalEl))
            result.TotalCount = totalEl.GetInt64();

        if (root.TryGetProperty("data", out var dataEl) && dataEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in dataEl.EnumerateArray())
            {
                var resource = new ResourceSummary
                {
                    Id = GetString(item, "id"),
                    Name = GetString(item, "name"),
                    Type = GetString(item, "type"),
                    Location = GetString(item, "location"),
                    ResourceGroup = GetString(item, "resourceGroup"),
                    SubscriptionId = GetString(item, "subscriptionId"),
                    Kind = TryGetString(item, "kind")
                };

                if (item.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Object)
                {
                    resource.Tags = tagsEl.EnumerateObject()
                        .ToDictionary(p => p.Name, p => p.Value.GetString() ?? string.Empty);
                }

                if (item.TryGetProperty("sku", out var skuEl) && skuEl.ValueKind != JsonValueKind.Null)
                {
                    resource.Sku = skuEl.Clone();
                }

                result.Resources.Add(resource);
            }
        }

        _logger.LogDebug("Resource Graph returned {Count} resources", result.Resources.Count);
        return result;
    }

    private static string GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var val) ? val.GetString() ?? string.Empty : string.Empty;

    private static string? TryGetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var val) ? val.GetString() : null;

    private static string TruncateForLog(string s, int maxLength = 500) =>
        s.Length <= maxLength ? s : s[..maxLength] + "…";
}
