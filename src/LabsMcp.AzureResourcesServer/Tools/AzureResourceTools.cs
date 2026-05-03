using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using LabsMcp.AzureResourcesServer.Models;
using LabsMcp.AzureResourcesServer.Services;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

namespace LabsMcp.AzureResourcesServer.Tools;

/// <summary>
/// MCP tools for discovering and inspecting Azure resources.
/// </summary>
[McpServerToolType]
public sealed class AzureResourceTools
{
    private readonly ResourceGraphClient _graphClient;
    private readonly ArmResourceClient _armClient;
    private readonly AzureResourcesOptions _options;
    private readonly ILogger<AzureResourceTools> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public AzureResourceTools(
        ResourceGraphClient graphClient,
        ArmResourceClient armClient,
        IOptions<AzureResourcesOptions> options,
        ILogger<AzureResourceTools> logger)
    {
        _graphClient = graphClient;
        _armClient = armClient;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Searches Azure resources across one or more subscriptions using a structured filter.
    /// </summary>
    [McpServerTool(Name = "azure.resources.search", ReadOnly = true)]
    [Description(
        "Search Azure resources across one or more subscriptions. " +
        "Supports structured filters with AND/OR/NOT logic, field matching (name, type, " +
        "resourceGroup, location), and tag matching. Returns paginated results with an " +
        "optional skipToken for fetching subsequent pages.")]
    public async Task<string> SearchResourcesAsync(
        [Description("Array of Azure subscription IDs to search (1–10 subscriptions).")]
        string[] subscriptionIds,

        [Description(
            "Structured filter tree. Supported node types:\n" +
            "- { \"type\": \"and\", \"conditions\": [...] }\n" +
            "- { \"type\": \"or\",  \"conditions\": [...] }\n" +
            "- { \"type\": \"not\", \"condition\": {...} }\n" +
            "- { \"type\": \"field\", \"field\": \"name|type|resourceGroup|location\", " +
            "\"operator\": \"contains|eq|startsWith|endsWith\", \"value\": \"...\" }\n" +
            "- { \"type\": \"tag\", \"key\": \"env\", \"value\": \"prod\", \"exact\": true }\n" +
            "- { \"type\": \"typeIn\", \"types\": [\"microsoft.compute/virtualmachines\"] }")]
        FilterNode? filter,

        [Description("Maximum number of results (1–200). Defaults to the server-configured default.")]
        int? limit,

        [Description("Pagination token returned by a previous search call. Pass null for the first page.")]
        string? skipToken,

        CancellationToken cancellationToken)
    {
        // --- Validation ---
        if (subscriptionIds == null || subscriptionIds.Length == 0)
            return ErrorResult("subscriptionIds must contain at least one subscription ID.");

        if (subscriptionIds.Length > _options.MaxSubscriptions)
            return ErrorResult($"Too many subscriptions. Maximum allowed: {_options.MaxSubscriptions}.");

        if (_options.AllowedSubscriptions.Count > 0)
        {
            var disallowed = subscriptionIds
                .Where(id => !_options.AllowedSubscriptions.Contains(id, StringComparer.OrdinalIgnoreCase))
                .ToList();
            if (disallowed.Count > 0)
                return ErrorResult($"Subscription(s) not permitted: {string.Join(", ", disallowed)}.");
        }

        int effectiveLimit = Math.Clamp(limit ?? _options.DefaultLimit, 1, 200);

        // --- Execute ---
        try
        {
            var result = await _graphClient.SearchAsync(
                subscriptionIds,
                filter,
                effectiveLimit,
                skipToken,
                _options.MaxFilterNodes,
                cancellationToken);

            return JsonSerializer.Serialize(result, JsonOptions);
        }
        catch (ArgumentException ex)
        {
            _logger.LogWarning("Invalid filter: {Message}", ex.Message);
            return ErrorResult($"Invalid filter: {ex.Message}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError("Search failed: {ExceptionType} – {Message}", ex.GetType().Name, ex.Message);
            return ErrorResult($"Search failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Retrieves full details for a single Azure resource by its resource ID.
    /// </summary>
    [McpServerTool(Name = "azure.resources.get", ReadOnly = true)]
    [Description(
        "Fetch full ARM details for a single Azure resource by its resource ID. " +
        "Includes properties, tags, identity, SKU, and other provider-specific fields. " +
        "When apiVersion is omitted the server infers it from a built-in provider map " +
        "or a live provider metadata lookup.")]
    public async Task<string> GetResourceAsync(
        [Description(
            "Full ARM resource ID, e.g. " +
            "/subscriptions/{subId}/resourceGroups/{rg}/providers/Microsoft.Compute/virtualMachines/{name}")]
        string resourceId,

        [Description("Optional ARM API version (e.g. '2024-03-01'). Inferred automatically when omitted.")]
        string? apiVersion,

        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
            return ErrorResult("resourceId must not be empty.");

        try
        {
            var detail = await _armClient.GetAsync(resourceId, apiVersion, cancellationToken);
            return JsonSerializer.Serialize(detail, JsonOptions);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError("GetResource failed for {ResourceId}: {ExceptionType} – {Message}",
                resourceId, ex.GetType().Name, ex.Message);
            return ErrorResult($"GetResource failed: {ex.Message}");
        }
    }

    private static string ErrorResult(string message) =>
        JsonSerializer.Serialize(new { error = message }, JsonOptions);
}
