# Phase 18 — Geo-Replication

> **Goal**: Admin page for managing geo-replication — remote cluster CRUD, replication policy
> management, failover operations, pause/resume replication, and cross-cluster status monitoring.  
> **Reference**: Kafka MirrorMaker 2 / Confluent Cluster Linking / Pulsar Geo-Replication console.  
> **Depends on**: Phase 02 (API), Phase 03 (State), Phase 04 (shared components).

---

## Core DTOs (from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`)

| DTO | Description |
|-----|-------------|
| `RemoteClusterDto` | Cluster id, name, endpoint, status, latency |
| `ReplicationPolicyDto` | Policy id, source → target, topics, mode (async/sync), lag |
| `FailoverDto` | Failover id, type, status, initiated time |

## Admin Methods (IStreamingAdminService)

- `ListRemoteClustersAsync(ct)` / `GetRemoteClusterAsync(id, ct)`
- `AddRemoteClusterAsync(dto, ct)` / `RemoveRemoteClusterAsync(id, ct)`
- `ListReplicationPoliciesAsync(ct)` / `CreateReplicationPolicyAsync(dto, ct)`
- `DeleteReplicationPolicyAsync(id, ct)`
- `PauseReplicationAsync(policyId, ct)` / `ResumeReplicationAsync(policyId, ct)`
- `InitiateFailoverAsync(dto, ct)` / `GetFailoverStatusAsync(id, ct)`

---

## UI Wireframe

```
Geo-Replication
══════════════════════════════════════════════════════════════

Remote Clusters
────────────────────────────────────────────────────────────
Name           Endpoint                  Latency  Status  Actions
us-east-1      https://east.beep.io      12ms     ● OK     [⋮]
eu-west-1      https://eu.beep.io        85ms     ● OK     [⋮]
ap-south-1     https://ap.beep.io        —        ✗ Down   [⋮]
                                    [+ Add Cluster]

Replication Policies
────────────────────────────────────────────────────────────
Policy         Source → Target        Topics    Mode   Lag    Status
orders-mirror  local → us-east-1     orders    Async  2.1s   ● Active
payments-sync  local → eu-west-1     payments  Sync   0ms    ● Active
all-backup     local → ap-south-1    *         Async  —      ⏸ Paused
                                    [+ Create Policy]

[Initiate Failover]
```

---

## TODO Checklist

### 18-A — Replication Overview Page

**Folder**: `Components/Pages/Replication/`

#### `ReplicationOverviewPage.razor`
- [ ] `@page "/replication"`
- [ ] **Remote Clusters** section: `MudTable` (Name, Endpoint, Latency, Status, Actions)
- [ ] `[+ Add Cluster]` → `AddRemoteClusterDialog`
- [ ] **Replication Policies** section: `MudTable` (Policy, Source→Target, Topics, Mode, Lag, Status, Actions)
- [ ] `[+ Create Policy]` → `CreateReplicationPolicyDialog`
- [ ] `[Initiate Failover]` → `FailoverDialog`
- [ ] Actions per cluster: Edit, Remove, Test Connection
- [ ] Actions per policy: Pause/Resume, Edit, Delete

#### `ReplicationOverviewPage.razor.cs`
- [ ] `IState<ReplicationState>`, `IDispatcher`
- [ ] `OnInitializedAsync` → dispatch `LoadRemoteClustersAction`, `LoadReplicationPoliciesAction`

---

### 18-B — Add Remote Cluster Dialog

#### `AddRemoteClusterDialog.razor`
- [ ] `MudDialog` — cluster name, endpoint URL, auth credentials (masked)
- [ ] `[Test Connection]` button with inline status
- [ ] `[Cancel]` / `[Add Cluster]`

---

### 18-C — Create Replication Policy Dialog

#### `CreateReplicationPolicyDialog.razor`
- [ ] Policy name, Source cluster, Target cluster (select from remote clusters)
- [ ] Topics: All (`*`) or specific topic multi-select
- [ ] Mode: Async / Sync radio buttons
- [ ] `[Cancel]` / `[Create Policy]`

---

### 18-D — Failover Dialog

#### `FailoverDialog.razor`
- [ ] Select target cluster
- [ ] Failover type: Planned / Unplanned (emergency)
- [ ] Warning banner for unplanned failover
- [ ] `[Cancel]` / `[Initiate Failover]`

---

### 18-E — API Endpoints (ApiService)

#### `GeoReplicationEndpoints.cs` (partial)
- [ ] `GET    /api/replication/clusters`             → `admin.ListRemoteClustersAsync(ct)`
- [ ] `GET    /api/replication/clusters/{id}`         → `admin.GetRemoteClusterAsync(id, ct)`
- [ ] `POST   /api/replication/clusters`             → `admin.AddRemoteClusterAsync(dto, ct)`
- [ ] `DELETE /api/replication/clusters/{id}`         → `admin.RemoveRemoteClusterAsync(id, ct)`
- [ ] `GET    /api/replication/policies`             → `admin.ListReplicationPoliciesAsync(ct)`
- [ ] `POST   /api/replication/policies`             → `admin.CreateReplicationPolicyAsync(dto, ct)`
- [ ] `DELETE /api/replication/policies/{id}`         → `admin.DeleteReplicationPolicyAsync(id, ct)`
- [ ] `PATCH  /api/replication/policies/{id}/pause`  → `admin.PauseReplicationAsync(id, ct)`
- [ ] `PATCH  /api/replication/policies/{id}/resume` → `admin.ResumeReplicationAsync(id, ct)`
- [ ] `POST   /api/replication/failover`             → `admin.InitiateFailoverAsync(dto, ct)`
- [ ] `GET    /api/replication/failover/{id}`         → `admin.GetFailoverStatusAsync(id, ct)`
- [ ] All endpoints return `OperationResult<T>`

---

### 18-F — Fluxor State (Web.Web)

**Folder**: `Store/Replication/`

#### `ReplicationState.cs`
- [ ] `record ReplicationState(ImmutableList<RemoteClusterDto> Clusters, ImmutableList<ReplicationPolicyDto> Policies, FailoverDto? ActiveFailover, bool IsLoading, string? Error)`

#### `ReplicationActions.cs`
- [ ] Load/success/failure actions for clusters, policies, failover
- [ ] CRUD actions for each entity

#### `ReplicationReducers.cs` + `ReplicationEffects.cs`
#### `IReplicationApiClient.cs` + `ReplicationApiClient.cs`

---

### 18-G — Form Models (Web.Web)

**Folder**: `Models/Replication/`

- [ ] `RemoteClusterFormModel.cs` — `Name`, `Endpoint`, `AuthToken` (masked)
- [ ] `ReplicationPolicyFormModel.cs` — `Name`, `SourceCluster`, `TargetCluster`, `Topics[]`, `Mode`
- [ ] `FailoverFormModel.cs` — `TargetCluster`, `Type` (Planned/Unplanned)

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Pages/Replication/
    ReplicationOverviewPage.razor / .razor.cs
    AddRemoteClusterDialog.razor / .razor.cs
    CreateReplicationPolicyDialog.razor / .razor.cs
    FailoverDialog.razor / .razor.cs
  Store/Replication/
    ReplicationState.cs / ReplicationFeature.cs
    ReplicationActions.cs / ReplicationReducers.cs / ReplicationEffects.cs
    IReplicationApiClient.cs / ReplicationApiClient.cs
  Models/Replication/
    RemoteClusterFormModel.cs / ReplicationPolicyFormModel.cs / FailoverFormModel.cs

Beep.StreamingEvents.Web.ApiService/
  Endpoints/
    GeoReplicationEndpoints.cs
```

---

*← [Phase 17 — Connectors](Phase-17-Connectors.md) | [Phase 19 — KV & Object Store](Phase-19-KvObjectStore.md) →*
