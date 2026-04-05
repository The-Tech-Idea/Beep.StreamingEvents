# Phase 02 — API Service (Minimal API Endpoints wrapping IStreamingAdminService)

> **Goal**: Implement the full API surface in `Beep.StreamingEvents.Web.ApiService` as thin Minimal API
> endpoints that call `IStreamingAdminService` from the core framework (~130 methods).  
> No service layer to create — core already has it. Just endpoints + SignalR hub.  
> **Output**: All `/api/v1/...` endpoints returning core DTOs. SignalR hub for push. Clean build.  
> **Depends on**: Phase 00 (project wiring), Phase 01 (DTO access verified).

---

## R3 Alignment — What Already Exists

### Core Service (`IStreamingAdminService` — ~130 methods)
**DO NOT recreate. Register the core implementation and call it from endpoints.**

The core `IStreamingAdminService` is implemented by `StreamingAdminService` which wraps `EventStreamingCoordinator`.
All methods return `OperationResult<T>` or `Task<OperationResult<T>>`.

| Domain Group | Core Methods (approximate) |
|---|---|
| **Cluster** | `GetClusterSummaryAsync`, `GetNodesAsync`, `GetNodeDetailAsync`, `DrainNodeAsync`, `GetIsrStatusAsync` |
| **Topics** | `ListTopicsAsync`, `DescribeTopicAsync`, `CreateTopicAsync`, `DeleteTopicAsync`, `AlterTopicConfigAsync`, `GetTopicPartitionsAsync`, `PurgeTopicAsync` |
| **Consumers** | `ListConsumerGroupsAsync`, `DescribeConsumerGroupAsync`, `ResetConsumerGroupAsync`, `DeleteConsumerGroupAsync`, `GetConsumerLagAsync` |
| **Messages** | `GetMessagesAsync`, `ProduceMessageAsync`, `ProduceBatchAsync`, `TailMessagesAsync` |
| **DLQ** | `GetDlqEntriesAsync`, `ReplayDlqEntryAsync`, `PurgeDlqAsync`, `GetDlqStatsAsync` |
| **Sagas** | `GetSagaInstancesAsync`, `GetSagaDetailAsync`, `CompensateSagaAsync`, `GetSagaTimeoutsAsync` |
| **Schemas** | `ListSchemasAsync`, `GetSchemaAsync`, `RegisterSchemaAsync`, `DeleteSchemaAsync`, `ValidateSchemaAsync`, `CheckCompatibilityAsync` |
| **Tenants** | `ListTenantsAsync`, `CreateTenantAsync`, `UpdateTenantAsync`, `DeleteTenantAsync`, `SuspendTenantAsync`, `ActivateTenantAsync`, `RetireTenantAsync`, `GetTenantEventsAsync` |
| **Metrics** | `GetCurrentMetricsAsync`, `GetMetricSeriesAsync`, `GetMetricHistoryAsync`, `GetAvailableMetricsAsync`, `GetAlertHistoryAsync` |
| **Storage** | `GetStorageProvidersAsync`, `TriggerCompactionAsync`, `GetStorageStatsAsync`, `GetTierDistributionAsync`, `GetMigrationStatusAsync` |
| **Security** | `ListAclsAsync`, `CreateAclAsync`, `DeleteAclAsync`, `ValidateTokenAsync`, `GetAuthConfigAsync`, `UpdateAuthConfigAsync`, `GetAuditLogAsync` |
| **Connectors** | `ListConnectorsAsync`, `CreateConnectorAsync`, `DeleteConnectorAsync`, `PauseConnectorAsync`, `ResumeConnectorAsync`, `RestartConnectorAsync`, `GetConnectorHealthAsync`, `GetConnectorTypesAsync` |
| **Replication** | `ListRemoteClustersAsync`, `AddRemoteClusterAsync`, `RemoveRemoteClusterAsync`, `ListReplicationPoliciesAsync`, `CreateReplicationPolicyAsync`, `DeleteReplicationPolicyAsync`, `TriggerFailoverAsync`, `PauseReplicationAsync`, `ResumeReplicationAsync` |
| **Functions** | `ListFunctionsAsync`, `DeployFunctionAsync`, `StartFunctionAsync`, `StopFunctionAsync`, `PauseFunctionAsync`, `ResumeFunctionAsync`, `DeleteFunctionAsync`, `GetFunctionStatusAsync` |
| **KV Store** | `ListKvBucketsAsync`, `CreateKvBucketAsync`, `DeleteKvBucketAsync`, `GetKvEntryAsync`, `PutKvEntryAsync`, `DeleteKvEntryAsync`|
| **Object Store** | `ListObjectBucketsAsync`, `CreateObjectBucketAsync`, `DeleteObjectBucketAsync`, `PutObjectAsync`, `GetObjectAsync`, `DeleteObjectAsync` |
| **Query (BeepQL)** | `ExecuteQueryAsync`, `ExplainQueryAsync`, `ListContinuousQueriesAsync`, `CreateContinuousQueryAsync`, `DeleteContinuousQueryAsync` |
| **Subscriptions** | `ListSubscriptionsAsync`, `CreateSubscriptionAsync`, `DeleteSubscriptionAsync`, `PauseSubscriptionAsync`, `ResumeSubscriptionAsync` |
| **Rate Limits** | `GetRateLimitConfigAsync`, `UpdateRateLimitConfigAsync`, `GetQuotaUsageAsync`, `ListScheduledMessagesAsync`, `CancelScheduledMessageAsync` |
| **Encryption** | `ListEncryptionKeysAsync`, `GenerateKeyAsync`, `RotateKeyAsync`, `GetTopicEncryptionConfigAsync`, `SetTopicEncryptionConfigAsync` |
| **Lineage** | `GetLineageGraphAsync`, `GetTopicLineageAsync` |
| **Config** | `ValidateConfigAsync`, `GetPlaygroundStatusAsync` |

### SignalR Hub Interface (`IStreamingHubClient` — from Web.Contracts)
Already defined with 7 push methods:
- `ReceiveMetricsSnapshot(MetricsSnapshotViewModel)`
- `ReceiveEventTailEntry(EventTailEntryViewModel)`
- `ReceiveNodeStatusUpdate(NodeStatusViewModel)`
- `ReceiveMigrationProgress(MigrationProgressViewModel)`
- `ReceiveDlqAlert(DlqAlertViewModel)`
- `ReceiveSchemaCompatAlert(SchemaCompatAlertViewModel)`
- `ReceiveConsumerLagUpdate(ConsumerLagUpdateViewModel)`

---

## Why No MediatR / No Service Layer?

| MediatR approach | Direct approach (R3) |
|---|---|
| `endpoint → IRequest → IRequestHandler → coordinator.X()` | `endpoint → IStreamingAdminService.X()` |
| 32+ extra handler files | Zero handler files |
| Duplicates service interface | Service already exists in core |

The core `IStreamingAdminService` **is** the service layer. Endpoints call it directly.

---

## Design Rules

- **No `StreamingAdminService` partials in ApiService** — the service exists in core, just DI-register it
- **Endpoint groups** — each domain area has `XxxEndpoints.cs` with `static MapXxxEndpoints(IEndpointRouteBuilder)`
- **No raw exceptions** — `IStreamingAdminService` already returns `OperationResult<T>`, map to HTTP results
- **Cancellation tokens** on all async methods
- **Use `ApiRouteConstants`** from Web.Contracts for all route prefixes

---

## TODO Checklist

### 02-A — DI Registration

**File**: `ApiService/Program.cs`
- [ ] Register core coordinator: `builder.Services.AddSingleton<EventStreamingCoordinator>(sp => ...)`
- [ ] Register core service: `builder.Services.AddSingleton<IStreamingAdminService, StreamingAdminService>()`
- [ ] Register SignalR: `builder.Services.AddSignalR()`
- [ ] Configure OpenAPI: `builder.Services.AddOpenApi()`
- [ ] Map all endpoint groups: `app.MapAllBeepEndpoints()`
- [ ] Map SignalR hub: `app.MapHub<StreamingHub>("/hubs/streaming")`

### 02-B — Minimal API Endpoint Groups

**Folder**: `ApiService/Endpoints/`

Each file: `static class XxxEndpoints` with one `MapXxxEndpoints(IEndpointRouteBuilder)` extension.  
Endpoints inject `IStreamingAdminService` directly.

**Endpoint pattern** (all endpoints follow this):
```csharp
// TopicEndpoints.cs
namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;

public static class TopicEndpoints
{
    public static IEndpointRouteBuilder MapTopicEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Topics).WithTags("Topics").WithOpenApi();

        group.MapGet("/", async (IStreamingAdminService service,
            int page = 1, int pageSize = 25, string? search = null,
            CancellationToken ct = default) =>
        {
            var result = await service.ListTopicsAsync(page, pageSize, search, ct);
            return result.Success ? Results.Ok(result.Data) : Results.Problem(result.Error, statusCode: result.StatusCode);
        });

        group.MapPost("/", async (IStreamingAdminService service, CreateTopicDto dto, CancellationToken ct) =>
        {
            var result = await service.CreateTopicAsync(dto, ct);
            return result.Success ? Results.Created($"{ApiRouteConstants.Topics}/{dto.Name}", result.Data) : Results.Problem(result.Error, statusCode: result.StatusCode);
        });
        // DELETE, PATCH /config, etc.
        return app;
    }
}
```

#### Core Domain Endpoints (original)
- [ ] `ClusterEndpoints.cs` — GET /cluster, GET /nodes, GET /nodes/{id}, POST /nodes/{id}/drain, GET /isr-status
- [ ] `TopicEndpoints.cs` — GET/POST/DELETE topics, PATCH config, GET partitions, POST purge
- [ ] `ConsumerGroupEndpoints.cs` — GET groups, GET group detail, POST reset-offset, DELETE group, GET lag
- [ ] `MessageEndpoints.cs` — GET messages, POST produce, POST produce-batch, GET tail (SSE)
- [ ] `ReliabilityEndpoints.cs` — DLQ (GET/POST replay/DELETE purge/GET stats), Sagas (GET/POST compensate), Outbox (GET)
- [ ] `SchemaEndpoints.cs` — GET list, GET detail, POST register, DELETE, POST validate, POST compatibility
- [ ] `TenantEndpoints.cs` — CRUD + POST suspend/activate/retire + GET events
- [ ] `MetricsEndpoints.cs` — GET current, GET series, GET history, GET available, GET alerts
- [ ] `StorageEndpoints.cs` — GET providers, POST compact, GET stats, GET tier-distribution, GET migration-status
- [ ] `SecurityEndpoints.cs` — ACL CRUD, POST validate-token, GET/PUT auth-config, GET audit-log

#### New Domain Endpoints (R3)
- [ ] `ConnectorEndpoints.cs` — CRUD + pause/resume/restart + GET health + GET types
- [ ] `GeoReplicationEndpoints.cs` — Remote cluster CRUD, policy CRUD, POST failover, POST pause/resume
- [ ] `FunctionEndpoints.cs` — List, deploy, start/stop/pause/resume, delete, GET status
- [ ] `KvObjectStoreEndpoints.cs` — KV bucket CRUD + entry CRUD, Object bucket CRUD + object CRUD
- [ ] `QueryEndpoints.cs` — POST execute, POST explain, continuous query CRUD
- [ ] `SubscriptionEndpoints.cs` — CRUD + pause/resume
- [ ] `RateLimitEndpoints.cs` — GET/PUT config, GET usage, GET scheduled, DELETE scheduled
- [ ] `EncryptionEndpoints.cs` — List keys, POST generate, POST rotate, GET/PUT topic-encryption-config
- [ ] `LineageEndpoints.cs` — GET graph, GET topic-lineage
- [ ] `AlertEndpoints.cs` — GET alerts, POST acknowledge

#### Composition
- [ ] `EndpointExtensions.cs` — `MapAllBeepEndpoints()` composing all 20+ endpoint groups

### 02-C — SignalR Hub

**File**: `ApiService/Hubs/StreamingHub.cs`
- [ ] `StreamingHub : Hub<IStreamingHubClient>` (interface from Web.Contracts)
- [ ] Group management: join/leave by topic, tenant, etc. using `HubGroupNames` from Contracts
- [ ] Hub methods (client → server): `JoinTopicGroup`, `LeaveTopicGroup`, `JoinTenantGroup`, etc.

**File**: `ApiService/Hubs/Broadcasters/MetricsBroadcaster.cs`
- [ ] Background service pushing `MetricsSnapshotViewModel` every N seconds
- [ ] Calls `IStreamingAdminService.GetCurrentMetricsAsync()` for fresh data

### 02-D — Health Check

**File**: `ApiService/Infrastructure/Health/StreamingHealthCheck.cs`
- [ ] `IHealthCheck` that calls `IStreamingAdminService.GetClusterSummaryAsync()`
- [ ] Returns `Healthy` if coordinator responds, `Degraded`/`Unhealthy` otherwise

---

## Target File Summary

| Category | Files | Notes |
|----------|-------|-------|
| Core endpoint groups | 10 | Cluster, Topics, Consumers, Messages, Reliability, Schema, Tenants, Metrics, Storage, Security |
| New R3 endpoint groups | 10 | Connectors, GeoReplication, Functions, KvObjectStore, Query, Subscriptions, RateLimits, Encryption, Lineage, Alerts |
| Composition | 1 | `EndpointExtensions.cs` |
| SignalR | 2 | `StreamingHub.cs`, `MetricsBroadcaster.cs` |
| Health | 1 | `StreamingHealthCheck.cs` |
| **Total New Files** | **~24** | **Zero service partial files — core provides the service** |

> Previous plan had 10 service partial files + 9 endpoint files = 19. Now: 20 endpoint files + 4 infra = 24 — but covers 2x the functionality with zero service code duplication.

---

## Verification Criteria

1. `dotnet build ApiService` → **0 errors**
2. `GET /api/v1/topics` returns `200` with JSON array
3. `GET /api/v1/cluster` returns `200` with cluster summary
4. `POST /api/v1/topics` with valid body returns `201`
5. `/openapi/v1.json` accessible in development (shows all 20+ endpoint groups)
6. No `using MediatR` anywhere in the project
7. No `StreamingAdminService` partial files in ApiService (service lives in core)
8. SignalR endpoint `/hubs/streaming` reachable (returns 101 upgrade)
9. Health check at `/health` responds
