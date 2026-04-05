# Runtime Bootstrap

This guide defines the canonical bootstrap flow for single-node host integration.

## Canonical Path

Use this path when a host application needs to build a real node runtime from configuration:

1. Normalize host configuration with `BeepStreamHostConfiguration.Create(...)`.
2. Produce a `BeepStreamConfigFile`.
3. Build the runtime with `BeepStreamRuntimeFactory.Create(...)`.
4. Register or start the returned `BeepStreamRuntime.Node` and supporting services.

This is the canonical host bootstrap path used by the repo's host applications.

## Roles

| Type | Role | Use It When |
|---|---|---|
| `BeepStreaming` | Public convenience facade | You want quick in-memory, config-file, storage-backed, or cluster helpers without wiring the runtime manually. |
| `BeepStreamHostConfiguration` | Host-configuration normalizer | Your host starts from `IConfiguration`, environment variables, or another key/value source. |
| `BeepStreamRuntimeFactory` | Canonical node runtime builder | You need the fully built runtime with node, storage provider, broker adapter, serializer, payload store, and optional tier migration service. |

## Recommended Host Flow

```csharp
using TheTechIdea.Beep.StreamandEvents;

var streamConfig = BeepStreamHostConfiguration.Create(key => configuration[key]);
var streamRuntime = BeepStreamRuntimeFactory.Create(
    streamConfig,
    configuration["nodeId"] ?? "api-node");

var node = streamRuntime.Node;
var coordinator = streamRuntime.Coordinator;
var broker = streamRuntime.BrokerAdapter;
var storage = streamRuntime.StorageProvider;
var payloadStore = streamRuntime.PayloadStore;
var tierMigration = streamRuntime.TierMigrationService;
```

This keeps host bootstrapping consistent and avoids hand-assembling `EventStreamingCoordinator`, provider wiring, and optional tier services in each host.

## Real Repository Usage

The shared path is already used in host entry points:

- `Beep.StreamingEvents.Console/PlatformHost.cs`
- `Beep.StreamingEvents.Web/Beep.StreamingEvents.Web.ApiService/Program.cs`
- `Beep.StreamingEvents.Web/Beep.StreamingEvents.Demo.Node/Program.cs`

These hosts all follow the same shape:

1. collect host configuration
2. normalize it through `BeepStreamHostConfiguration`
3. build the runtime through `BeepStreamRuntimeFactory`
4. register the runtime pieces the host needs

## Relationship To `BeepStreaming`

`BeepStreaming` remains the public facade, but it does not replace the canonical host path.

### Use `BeepStreaming` for convenience entry points

- `CreateInMemory()` for development and tests
- `CreateFromConfig()` for simple config-file driven node startup
- `CreateWithStorage()` for programmatic storage-backed node creation
- `CreateCluster()` and `CreateClusterFromConfig()` for cluster composition

### Use `BeepStreamHostConfiguration` plus `BeepStreamRuntimeFactory` for host integration

This is the preferred path for:

- console hosts
- web/API hosts
- daemon-style node processes
- hosts that need access to runtime subcomponents for dependency injection

## Important Exception

`BeepStreaming.CreateInMemory(...)` intentionally remains a separate fast path.

It is still the right choice for broker-only development and tests where full shared host bootstrap is unnecessary.

## Config-File Convenience Wrapper

`BeepStreaming.CreateFromConfig(...)` is still valid, but it should be understood as a convenience wrapper:

1. load `BeepStreamConfigFile`
2. translate to `BeepStreamingOptions`
3. resolve providers
4. call `BeepStreamRuntimeFactory.Create(...)` for storage-backed or tier-enabled nodes
5. fall back to `CreateInMemory(...)` for the lightweight in-memory path

## Cluster Note

This guide is for single-node runtime bootstrap.

Cluster creation remains a separate public flow through `BeepStreaming.CreateCluster(...)`, `CreateClusterFromConfig(...)`, and `CreateInMemoryCluster(...)`.

## Guidance

### Do

- use `BeepStreamHostConfiguration.Create(...)` when the host starts from `IConfiguration` or environment variables
- use `BeepStreamRuntimeFactory.Create(...)` when the host needs a fully constructed runtime
- register `BeepStreamRuntime` parts in DI instead of reconstructing them independently

### Do Not

- hand-assemble `EventStreamingCoordinator` in hosts that already fit the shared bootstrap path
- bypass `BeepStreamRuntimeFactory` when tiered storage or payload-store wiring is needed
- treat `CreateInMemory(...)` as the canonical host-integration pattern

## Validation Baseline

When you change bootstrap behavior on a machine with only the .NET 10 SDK installed, validate with:

```powershell
dotnet build .\Beep.StreamingEvents\Beep.StreamingEvents.csproj --no-restore -p:TargetFramework=net10.0 -v minimal
```