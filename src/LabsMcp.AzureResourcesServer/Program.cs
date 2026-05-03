using LabsMcp.AzureResourcesServer.Models;
using LabsMcp.AzureResourcesServer.Services;
using LabsMcp.AzureResourcesServer.Tools;
using ModelContextProtocol.Server;

var builder = WebApplication.CreateBuilder(args);

// ── Configuration ────────────────────────────────────────────────────────────
builder.Services.Configure<AzureResourcesOptions>(
    builder.Configuration.GetSection(AzureResourcesOptions.SectionName));

// ── Logging ──────────────────────────────────────────────────────────────────
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

// Override logging level from AzureResources:LoggingLevel env var / appsettings
var loggingSection = builder.Configuration.GetSection("AzureResources:LoggingLevel");
if (!string.IsNullOrWhiteSpace(loggingSection.Value) &&
    Enum.TryParse<LogLevel>(loggingSection.Value, ignoreCase: true, out var logLevel))
{
    builder.Logging.SetMinimumLevel(logLevel);
}

// ── Azure services ────────────────────────────────────────────────────────────
builder.Services.AddSingleton<AzureCredentialProvider>();

builder.Services.AddHttpClient<ResourceGraphClient>();
builder.Services.AddHttpClient<ArmResourceClient>();

// ── MCP Server ────────────────────────────────────────────────────────────────
builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new ModelContextProtocol.Protocol.Implementation
        {
            Name = "labs-mcp-azure-resources",
            Version = "1.0.0"
        };
    })
    .WithHttpTransport()
    .WithTools<AzureResourceTools>();

var app = builder.Build();

app.MapMcp();

app.Run();
