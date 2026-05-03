# Labs MCP

A collection of Model Context Protocol (MCP) servers built with the [MCP .NET SDK](https://github.com/modelcontextprotocol/csharp-sdk).

---

## Azure Resources MCP Server

An HTTP-based MCP server that exposes Azure Resource discovery and detail retrieval as MCP tools. It uses **Azure Resource Graph** for fast, queryable resource search and the **ARM REST API** for full resource details.

### Tools

| Tool name | Description |
|---|---|
| `azure.resources.search` | Search resources across subscriptions with a structured filter |
| `azure.resources.get` | Fetch full ARM details for a resource by its resource ID |

---

### Prerequisites

| Requirement | Version |
|---|---|
| .NET SDK | 8.0 or later |
| Azure CLI (or any supported credential) | Latest |

---

### Running locally

**1. Authenticate with Azure**

```bash
az login
```

Or set up any credential supported by [`DefaultAzureCredential`](https://docs.microsoft.com/azure/developer/dotnet/azure-sdk-authentication) (Managed Identity, environment variables, etc.).

**2. Build and run**

```bash
cd src/LabsMcp.AzureResourcesServer
dotnet run
```

The server listens on `http://localhost:5000` by default. Override with:

```bash
ASPNETCORE_URLS=http://localhost:8080 dotnet run
```

**3. Verify the server is running**

```bash
curl -s http://localhost:5000/mcp -N \
  -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"test","version":"1.0"}}}'
```

---

### Configuration

All settings can be overridden via environment variables or `appsettings.json`:

| Setting | Env var | Default | Description |
|---|---|---|---|
| `AzureResources:DefaultLimit` | `AzureResources__DefaultLimit` | `50` | Default page size (1–200) |
| `AzureResources:MaxSubscriptions` | `AzureResources__MaxSubscriptions` | `10` | Maximum subscription IDs per search call |
| `AzureResources:MaxFilterNodes` | `AzureResources__MaxFilterNodes` | `30` | Maximum nodes in a filter tree |
| `AzureResources:AllowedSubscriptions` | `AzureResources__AllowedSubscriptions__0` | _(none)_ | Optional allow-list of subscription IDs |
| `AzureResources:LoggingLevel` | `AzureResources__LoggingLevel` | `Information` | Logging level (Trace/Debug/Information/Warning/Error) |

**Example – restrict to two subscriptions via env vars:**

```bash
export AzureResources__AllowedSubscriptions__0=xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx
export AzureResources__AllowedSubscriptions__1=yyyyyyyy-yyyy-yyyy-yyyy-yyyyyyyyyyyy
dotnet run
```

---

### MCP JSON-RPC examples

All requests go to the `/mcp` endpoint using HTTP streaming (Streamable HTTP transport).

#### `tools/list` – discover available tools

```http
POST /mcp HTTP/1.1
Content-Type: application/json

{
  "jsonrpc": "2.0",
  "id": 1,
  "method": "tools/list",
  "params": {}
}
```

Response (abbreviated):

```json
{
  "jsonrpc": "2.0",
  "id": 1,
  "result": {
    "tools": [
      {
        "name": "azure.resources.search",
        "description": "Search Azure resources across one or more subscriptions...",
        "inputSchema": {
          "type": "object",
          "properties": {
            "subscriptionIds": { "type": "array", "items": { "type": "string" } },
            "filter": { "$ref": "#/$defs/FilterNode" },
            "limit": { "type": "integer" },
            "skipToken": { "type": "string" }
          },
          "required": ["subscriptionIds"]
        }
      },
      {
        "name": "azure.resources.get",
        "description": "Fetch full ARM details for a single Azure resource...",
        "inputSchema": {
          "type": "object",
          "properties": {
            "resourceId": { "type": "string" },
            "apiVersion": { "type": "string" }
          },
          "required": ["resourceId"]
        }
      }
    ]
  }
}
```

---

#### `tools/call` – `azure.resources.search`

**Simple search (list all VMs in westeurope):**

```json
{
  "jsonrpc": "2.0",
  "id": 2,
  "method": "tools/call",
  "params": {
    "name": "azure.resources.search",
    "arguments": {
      "subscriptionIds": ["xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"],
      "filter": {
        "type": "and",
        "conditions": [
          {
            "type": "typeIn",
            "types": ["microsoft.compute/virtualmachines"]
          },
          {
            "type": "field",
            "field": "location",
            "operator": "eq",
            "value": "westeurope"
          }
        ]
      },
      "limit": 20
    }
  }
}
```

**Search by tag (exact match):**

```json
{
  "jsonrpc": "2.0",
  "id": 3,
  "method": "tools/call",
  "params": {
    "name": "azure.resources.search",
    "arguments": {
      "subscriptionIds": ["xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"],
      "filter": {
        "type": "tag",
        "key": "environment",
        "value": "production",
        "exact": true
      },
      "limit": 50
    }
  }
}
```

**Pagination – fetch next page using skipToken:**

```json
{
  "jsonrpc": "2.0",
  "id": 4,
  "method": "tools/call",
  "params": {
    "name": "azure.resources.search",
    "arguments": {
      "subscriptionIds": ["xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"],
      "filter": null,
      "limit": 50,
      "skipToken": "<token from previous response>"
    }
  }
}
```

**NOT filter (exclude preview resources):**

```json
{
  "jsonrpc": "2.0",
  "id": 5,
  "method": "tools/call",
  "params": {
    "name": "azure.resources.search",
    "arguments": {
      "subscriptionIds": ["xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"],
      "filter": {
        "type": "not",
        "condition": {
          "type": "field",
          "field": "name",
          "operator": "contains",
          "value": "preview"
        }
      }
    }
  }
}
```

---

#### `tools/call` – `azure.resources.get`

**Get a VM by resource ID (API version inferred automatically):**

```json
{
  "jsonrpc": "2.0",
  "id": 6,
  "method": "tools/call",
  "params": {
    "name": "azure.resources.get",
    "arguments": {
      "resourceId": "/subscriptions/xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx/resourceGroups/my-rg/providers/Microsoft.Compute/virtualMachines/my-vm"
    }
  }
}
```

**Get a resource with an explicit API version:**

```json
{
  "jsonrpc": "2.0",
  "id": 7,
  "method": "tools/call",
  "params": {
    "name": "azure.resources.get",
    "arguments": {
      "resourceId": "/subscriptions/xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx/resourceGroups/my-rg/providers/Microsoft.Storage/storageAccounts/mystorageaccount",
      "apiVersion": "2023-05-01"
    }
  }
}
```

---

### Filter reference

The `filter` parameter for `azure.resources.search` is a JSON object tree that supports boolean logic:

| Node type | Properties | Description |
|---|---|---|
| `and` | `conditions: FilterNode[]` | All conditions must match |
| `or` | `conditions: FilterNode[]` | At least one condition must match |
| `not` | `condition: FilterNode` | Condition must NOT match |
| `field` | `field`, `operator`, `value` | Match a resource field |
| `tag` | `key`, `value?`, `exact?` | Match a resource tag |
| `typeIn` | `types: string[]` | Resource type is in the list |

**Allowed `field` values:** `name`, `type`, `resourceGroup`, `location`

**Allowed `operator` values:** `contains`, `eq`, `startsWith`, `endsWith`

**`tag` filter:**
- Omit `value` → checks that the tag key exists
- `exact: false` (default) → case-insensitive substring match on the value
- `exact: true` → case-insensitive equality match on the value

---

### Authentication

The server uses [`DefaultAzureCredential`](https://docs.microsoft.com/azure/developer/dotnet/azure-sdk-authentication) which automatically tries the following credential sources in order:

1. Environment variables (`AZURE_CLIENT_ID`, `AZURE_CLIENT_SECRET`, `AZURE_TENANT_ID`)
2. Workload identity (Kubernetes)
3. Managed identity
4. Azure CLI (`az login`)
5. Azure PowerShell
6. Visual Studio / VS Code

Token scope: `https://management.azure.com/.default`

The server **never logs** token values or credential secrets.

---

### Running tests

```bash
dotnet test tests/LabsMcp.AzureResourcesServer.Tests/
```

The test suite covers:
- AND / OR / NOT boolean logic
- All field operators (`contains`, `eq`, `startsWith`, `endsWith`)
- Tag filters (key-exists, contains, exact)
- `typeIn` filter with single and multiple types
- Nested filter trees
- KQL string escaping (double quotes, backslashes)
- Validation errors (unknown fields, unknown operators, empty conditions, max-node limit)

---

### Project structure

```
labs-mcp.sln
src/
  LabsMcp.AzureResourcesServer/
    Program.cs                        # HTTP MCP server setup
    appsettings.json                  # Default configuration
    Models/
      FilterModels.cs                 # AND/OR/NOT filter tree types
      ResourceModels.cs               # Config, resource DTOs
    Translation/
      KqlTranslator.cs                # Filter → Azure Resource Graph KQL
    Services/
      AzureCredentialProvider.cs      # DefaultAzureCredential wrapper
      ResourceGraphClient.cs          # Azure Resource Graph REST client
      ArmResourceClient.cs            # ARM GET client + API version inference
    Tools/
      AzureResourceTools.cs           # MCP tool definitions
tests/
  LabsMcp.AzureResourcesServer.Tests/
    KqlTranslatorTests.cs             # Unit tests for KQL translation
```

### SDK used

- [`ModelContextProtocol.AspNetCore`](https://www.nuget.org/packages/ModelContextProtocol.AspNetCore) v1.2.0 – official MCP .NET SDK with ASP.NET Core HTTP transport
- [`Azure.Identity`](https://www.nuget.org/packages/Azure.Identity) v1.21.0 – `DefaultAzureCredential`
