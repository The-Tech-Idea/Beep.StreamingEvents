# Phase 03 — State Management (Fluxor + Typed HTTP Client)

> **Goal**: Implement the Fluxor store slices for every domain, the typed HTTP client implementing
> `IStreamingAdminClient` from Web.Contracts, and the notification service implementation.  
> **Output**: All `Store/` feature slices compilable, `StreamingAdminHttpClient` implementing
> the existing `IStreamingAdminClient` interface with full method coverage.  
> **Depends on**: Phase 00 (Fluxor NuGet), Phase 01 (DTO access), Phase 02 (API endpoints exist).

---

## R3 Alignment — What Already Exists

### Web.Contracts Interfaces (DO NOT recreate)
- **`IStreamingAdminClient`** (~80 methods) — already in `Beep.StreamingEvents.Web.Contracts`
  - Covers: Cluster, Topics, Consumers, Messages, DLQ, Sagas, Schemas, Tenants, Metrics, Storage, Security, Connectors, Replication, Functions, KV, Objects, Query, Subscriptions, RateLimits, Encryption, Lineage
  - All methods return `Task<OperationResult<T>>` or `Task<OperationResult<PagedResult<T>>>`
- **`INotificationService`** — already in Web.Contracts with `ShowSuccess`, `ShowError`, `ShowInfo`, `ShowWarning`
- **`IStreamingHubClient`** — already in Web.Contracts with 7 push methods
- **`ApiRouteConstants`** — already in Web.Contracts with 24 route prefixes

### What THIS phase creates:
1. `StreamingAdminHttpClient` — **implements** the existing `IStreamingAdminClient` (HTTP calls to ApiService)
2. `MudNotificationService` — **implements** the existing `INotificationService`
3. Fluxor store slices (13+ domains)

---

## Design Rules

- One file per Fluxor concept: `State`, `Actions`, `Reducers`, `Effects` — all in own files
- `Effects` use `IStreamingAdminClient` (never `HttpClient` directly)
- `Reducers` are pure functions — no side effects, no DI
- State properties are `init`-only records — mutations only via reducers
- All `Effects` catch exceptions and dispatch `*FailedAction`

---

## TODO Checklist

### 03-A — Typed HTTP Client Implementation

**Folder**: `Web.Web/Services/`

> `IStreamingAdminClient` interface already exists in Web.Contracts — implement it, don't redefine it.

#### `StreamingAdminHttpClient.cs` (base partial — HttpClient + helpers)
```csharp
namespace Beep.StreamingEvents.Web.Web.Services;

using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Contracts.Constants;

public sealed partial class StreamingAdminHttpClient : IStreamingAdminClient
{
    private readonly HttpClient _http;
    private readonly ILogger<StreamingAdminHttpClient> _logger;

    public StreamingAdminHttpClient(HttpClient http, ILogger<StreamingAdminHttpClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    // Shared helpers
    private async Task<OperationResult<T>> GetAsync<T>(string url, CancellationToken ct) { ... }
    private async Task<OperationResult<TResult>> PostAsync<TRequest, TResult>(string url, TRequest body, CancellationToken ct) { ... }
    private async Task<OperationResult<bool>> DeleteAsync(string url, CancellationToken ct) { ... }
    private async Task<OperationResult<TResult>> PatchAsync<TRequest, TResult>(string url, TRequest body, CancellationToken ct) { ... }
    private async Task<OperationResult<TResult>> PutAsync<TRequest, TResult>(string url, TRequest body, CancellationToken ct) { ... }
}
```

#### Partial implementations (one per domain — implementing IStreamingAdminClient methods):
- [ ] `StreamingAdminHttpClient.Cluster.cs` — GetClusterSummary, GetNodes, GetNodeDetail, DrainNode, GetIsrStatus
- [ ] `StreamingAdminHttpClient.Topics.cs` — ListTopics, DescribeTopic, CreateTopic, DeleteTopic, AlterConfig, GetPartitions, PurgeTopic
- [ ] `StreamingAdminHttpClient.Consumers.cs` — ListGroups, DescribeGroup, ResetOffset, DeleteGroup, GetLag
- [ ] `StreamingAdminHttpClient.Messages.cs` — GetMessages, Produce, ProduceBatch
- [ ] `StreamingAdminHttpClient.Reliability.cs` — DLQ (Get/Replay/Purge/Stats), Sagas (Get/Detail/Compensate), Outbox (Get)
- [ ] `StreamingAdminHttpClient.Schema.cs` — List, Get, Register, Delete, Validate, CheckCompatibility
- [ ] `StreamingAdminHttpClient.Tenants.cs` — CRUD + Suspend/Activate/Retire + GetEvents
- [ ] `StreamingAdminHttpClient.Metrics.cs` — Current, Series, History, Available, AlertHistory
- [ ] `StreamingAdminHttpClient.Storage.cs` — Providers, Compact, Stats, TierDistribution, MigrationStatus
- [ ] `StreamingAdminHttpClient.Security.cs` — ACL CRUD, ValidateToken, AuthConfig, AuditLog
- [ ] `StreamingAdminHttpClient.Connectors.cs` — CRUD + Pause/Resume/Restart + Health + Types (NEW R3)
- [ ] `StreamingAdminHttpClient.GeoReplication.cs` — RemoteCluster CRUD, Policy CRUD, Failover, Pause/Resume (NEW R3)
- [ ] `StreamingAdminHttpClient.Functions.cs` — Deploy, Start/Stop/Pause/Resume, Delete, Status (NEW R3)
- [ ] `StreamingAdminHttpClient.KvStore.cs` — KV bucket+entry CRUD, Object bucket+object CRUD (NEW R3)
- [ ] `StreamingAdminHttpClient.Query.cs` — Execute, Explain, Continuous Query CRUD (NEW R3)
- [ ] `StreamingAdminHttpClient.Subscriptions.cs` — CRUD + Pause/Resume (NEW R3)
- [ ] `StreamingAdminHttpClient.RateLimits.cs` — Config Get/Update, QuotaUsage, Scheduled (NEW R3)
- [ ] `StreamingAdminHttpClient.Encryption.cs` — ListKeys, Generate, Rotate, TopicEncryptionConfig (NEW R3)
- [ ] `StreamingAdminHttpClient.Lineage.cs` — GetGraph, GetTopicLineage (NEW R3)

### 03-B — Notification Service Implementation

**Folder**: `Web.Web/Services/`

> `INotificationService` interface already in Web.Contracts — implement it.

#### `MudNotificationService.cs`
- [ ] Implements `INotificationService` using MudBlazor `ISnackbar`

### 03-C — Fluxor Store Slices

Each domain area gets its own subfolder under `Web.Web/Store/`.  
**Pattern for every slice** (4-file pattern):

#### Slices to create:

**Core domains (original)**:
- [ ] `Store/Cluster/` — ClusterState, ClusterActions, ClusterReducers, ClusterEffects
- [ ] `Store/Topics/` — TopicsState (Items, SelectedTopic, IsCreating, IsLoading, Error)
- [ ] `Store/Consumers/` — ConsumersState (Groups, SelectedGroup, IsResettingOffset, IsLoading, Error)
- [ ] `Store/Messages/` — MessagesState (Items, Filter, IsLoading, IsTailing, Error)
- [ ] `Store/Reliability/` — ReliabilityState (DlqEntries, SagaInstances, OutboxEntries, separate IsLoading flags)
- [ ] `Store/Schema/` — SchemaState, SchemaActions, SchemaReducers, SchemaEffects
- [ ] `Store/Tenants/` — TenantsState (includes Suspend/Activate/Retire actions from R3)
- [ ] `Store/Metrics/` — MetricsState (CurrentMetrics, Series, AlertHistory, AvailableMetrics)
- [ ] `Store/Storage/` — StorageState (Providers, Stats, TierDistribution, MigrationStatus)
- [ ] `Store/Security/` — SecurityState (Acls, AuthConfig, AuditLog)

**New R3 domains**:
- [ ] `Store/Connectors/` — ConnectorsState (items, health, types, selected)
- [ ] `Store/Functions/` — FunctionsState (items, deployments, selected status)
- [ ] `Store/Query/` — QueryState (result, explain, continuous queries, isExecuting)

> **Note**: GeoReplication, KV/Object, Subscriptions, RateLimits, Encryption, Lineage
> slices can be added in their respective phase files (Phase 18-23). Core + new essentials here.

### 03-D — Program.cs Registrations

**File**: `Web.Web/Program.cs`

- [ ] Register Fluxor: `builder.Services.AddFluxor(o => o.ScanAssemblies(typeof(Program).Assembly))`
- [ ] Register typed client: `builder.Services.AddHttpClient<IStreamingAdminClient, StreamingAdminHttpClient>(client => client.BaseAddress = new("https+http://apiservice"))`
- [ ] Register notification: `builder.Services.AddScoped<INotificationService, MudNotificationService>()`
- [ ] Add MudBlazor services: `builder.Services.AddMudServices()`

---

## Target File Summary

| Category | Files |
|----------|-------|
| Base HTTP client + helpers | 1 |
| Partial HTTP client implementations | 19 (10 original + 9 new R3 domains) |
| Notification service impl | 1 |
| Fluxor slices (13 domains × 4 files) | 52 |
| **Total New Files** | **~73** |

---

## Verification Criteria

1. `dotnet build Web.Web` → **0 errors**
2. `StreamingAdminHttpClient` implements all `IStreamingAdminClient` methods (~80)
3. All Fluxor slices register via assembly scanning
4. `MudNotificationService` resolves as `INotificationService`
5. No duplicate interface definitions (all come from Web.Contracts)
6. Redux DevTools work in browser (Fluxor actions visible)
2. All Fluxor `[FeatureState]` types have parameterless constructors (or `new()` init)
3. All `[ReducerMethod]` in `*Reducers.cs` classes are `public static`
4. All `[EffectMethod]` in `*Effects.cs` classes are `public async Task`
5. `IStreamingAdminClient` has no `HttpClient` leaking to callers
6. `INotificationService` registered as `Scoped` (UI-lifecycle tied)
7. Redux DevTools visible in browser when running in Development mode
