using Azure.Core;
using Azure.Identity;

namespace LabsMcp.AzureResourcesServer.Services;

/// <summary>
/// Provides Azure access tokens using <see cref="DefaultAzureCredential"/>.
/// Token acquisition failures are logged without exposing secret values.
/// </summary>
public sealed class AzureCredentialProvider
{
    private const string ManagementScope = "https://management.azure.com/.default";
    private readonly DefaultAzureCredential _credential;
    private readonly ILogger<AzureCredentialProvider> _logger;

    public AzureCredentialProvider(ILogger<AzureCredentialProvider> logger)
    {
        _logger = logger;
        _credential = new DefaultAzureCredential();
    }

    /// <summary>
    /// Acquires a bearer token for the Azure Management API.
    /// </summary>
    public async Task<string> GetTokenAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("Acquiring Azure management token via DefaultAzureCredential");
        try
        {
            var tokenRequest = new TokenRequestContext([ManagementScope]);
            var token = await _credential.GetTokenAsync(tokenRequest, cancellationToken);
            return token.Token;
        }
        catch (Exception ex)
        {
            // Log type and message only — never log the credential or any secret material.
            _logger.LogError("Failed to acquire Azure token: {ExceptionType} – {Message}",
                ex.GetType().Name, ex.Message);
            throw;
        }
    }
}
