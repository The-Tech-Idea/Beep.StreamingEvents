# Phase 17 — Connectors

> **Goal**: Admin page for managing streaming connectors — list, create, delete, pause,
> resume, restart connectors; view connector health; browse available connector types.  
> **Reference**: Kafka Connect UI / Debezium UI / Confluent Connector Hub.  
> **Depends on**: Phase 02 (API), Phase 03 (State), Phase 04 (shared components).

---

## Core DTOs (from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`)

| DTO | Description |
|-----|-------------|
| `ConnectorDto` | Connector id, name, type, status, config, health |
| `ConnectorCreateDto` | Name, type, config dictionary |
| `ConnectorStatusDto` | Running / paused / failed / stopped state + error info |
| `ConnectorTypeDto` | Available connector type, description, required config keys |

## Admin Methods (IStreamingAdminService)

- `ListConnectorsAsync(ct)` / `GetConnectorAsync(id, ct)`
- `CreateConnectorAsync(dto, ct)` / `DeleteConnectorAsync(id, ct)`
- `PauseConnectorAsync(id, ct)` / `ResumeConnectorAsync(id, ct)` / `RestartConnectorAsync(id, ct)`
- `GetConnectorHealthAsync(id, ct)`
- `ListConnectorTypesAsync(ct)`

---

## UI Wireframe

```
Connectors
══════════════════════════════════════════════════════════════

[+ Create Connector]           🔍 Search connectors...

Name              Type             Status      Health  Actions
──────────────────────────────────────────────────────────
pg-source         PostgreSQL CDC   ● Running   ✓ OK    [⋮]
s3-sink           S3 Sink          ● Running   ✓ OK    [⋮]
es-sink           ElasticSearch    ⏸ Paused    — N/A   [⋮]
mysql-source      MySQL CDC        ✗ Failed    ✗ Err   [⋮]

─── Connector Detail: pg-source ──────────────────────────
[Overview] [Configuration] [Health History]

  Type: PostgreSQL CDC    Status: ● Running
  Created: 2026-03-01     Last Restart: 2026-04-15
  
  Config Key              Value
  ─────────────────────────────
  database.hostname       db.example.com
  database.port           5432
  table.include.list      public.orders,public.payments
```

---

## TODO Checklist

### 17-A — Connector List Page

**Folder**: `Components/Pages/Connectors/`

#### `ConnectorListPage.razor`
- [ ] `@page "/connectors"`
- [ ] `MudTable` with columns: Name (link), Type (chip), Status (colored chip), Health icon, Actions
- [ ] Status chip: Running (green), Paused (blue), Failed (red), Stopped (grey)
- [ ] `[+ Create Connector]` → `CreateConnectorDialog`
- [ ] Row actions: View, Pause/Resume, Restart, Delete
- [ ] Search filter

#### `ConnectorListPage.razor.cs`
- [ ] `IState<ConnectorState>`, `IDispatcher`
- [ ] `OnInitializedAsync` → dispatch `LoadConnectorsAction`
- [ ] Action methods: `PauseConnector`, `ResumeConnector`, `RestartConnector`, `DeleteConnector`

---

### 17-B — Connector Detail Page

**Folder**: `Components/Pages/Connectors/`

#### `ConnectorDetailPage.razor`
- [ ] `@page "/connectors/{ConnectorId}"`
- [ ] Breadcrumb: Home › Connectors › `{ConnectorId}`
- [ ] `MudTabs`: Overview, Configuration, Health History
- [ ] **Overview**: Status card, type, creation date, last restart
- [ ] **Configuration**: Key/value table (editable for future)
- [ ] **Health History**: Timeline of health check results

#### `ConnectorDetailPage.razor.cs`
- [ ] `[Parameter] public string ConnectorId { get; set; } = ""`
- [ ] `OnParametersSetAsync` → dispatch `LoadConnectorDetailAction`

---

### 17-C — Create Connector Dialog

**Folder**: `Components/Pages/Connectors/`

#### `CreateConnectorDialog.razor`
- [ ] `MudDialog` — "Create Connector"
- [ ] Connector Name (`MudTextField`, required)
- [ ] Connector Type (`MudSelect` — from available types list)
- [ ] Dynamic config fields generated from `ConnectorTypeDto.RequiredConfigKeys`
- [ ] `[Cancel]` / `[Create]`

#### `CreateConnectorDialog.razor.cs`
- [ ] `ConnectorCreateFormModel Model { get; set; } = new()`
- [ ] Loads available types on init via `ListConnectorTypesAsync`
- [ ] Submit → dispatch `CreateConnectorAction`

---

### 17-D — API Endpoints (ApiService)

**Folder**: `Endpoints/` in `Beep.StreamingEvents.Web.ApiService`

#### `ConnectorEndpoints.cs` (partial)
- [ ] `GET    /api/connectors`              → `admin.ListConnectorsAsync(ct)`
- [ ] `GET    /api/connectors/{id}`         → `admin.GetConnectorAsync(id, ct)`
- [ ] `POST   /api/connectors`              → `admin.CreateConnectorAsync(dto, ct)`
- [ ] `DELETE /api/connectors/{id}`         → `admin.DeleteConnectorAsync(id, ct)`
- [ ] `PATCH  /api/connectors/{id}/pause`   → `admin.PauseConnectorAsync(id, ct)`
- [ ] `PATCH  /api/connectors/{id}/resume`  → `admin.ResumeConnectorAsync(id, ct)`
- [ ] `PATCH  /api/connectors/{id}/restart` → `admin.RestartConnectorAsync(id, ct)`
- [ ] `GET    /api/connectors/{id}/health`  → `admin.GetConnectorHealthAsync(id, ct)`
- [ ] `GET    /api/connectors/types`        → `admin.ListConnectorTypesAsync(ct)`
- [ ] All endpoints return `OperationResult<T>` from core

---

### 17-E — Fluxor State (Web.Web)

**Folder**: `Store/Connectors/`

#### `ConnectorState.cs`
- [ ] `record ConnectorState(ImmutableList<ConnectorDto> Connectors, ConnectorDto? Detail, ImmutableList<ConnectorTypeDto> AvailableTypes, bool IsLoading, string? Error, string SearchTerm)`

#### `ConnectorActions.cs`
- [ ] `LoadConnectorsAction`, `LoadConnectorsSuccessAction`, `LoadConnectorsFailureAction`
- [ ] `LoadConnectorDetailAction`, `LoadConnectorDetailSuccessAction`
- [ ] `CreateConnectorAction`, `DeleteConnectorAction`
- [ ] `PauseConnectorAction`, `ResumeConnectorAction`, `RestartConnectorAction`
- [ ] `LoadConnectorTypesAction`, `LoadConnectorTypesSuccessAction`
- [ ] `SetConnectorSearchTermAction`

#### `ConnectorReducers.cs` + `ConnectorEffects.cs`
#### `IConnectorApiClient.cs` + `ConnectorApiClient.cs`

---

### 17-F — Form Models (Web.Web)

**Folder**: `Models/Connectors/`

#### `ConnectorCreateFormModel.cs`
- [ ] `Name` (required), `TypeId` (required), `Config` (Dictionary<string, string>)

---

## Verification Criteria

- [ ] Connector list loads with correct status chips
- [ ] Pause/Resume/Restart actions update status without full reload
- [ ] Create dialog dynamically generates config fields based on selected type
- [ ] Health check result shown with icon + last check timestamp
- [ ] Delete requires confirmation dialog
- [ ] One class per file; no business logic in `.razor`

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Pages/Connectors/
    ConnectorListPage.razor / .razor.cs
    ConnectorDetailPage.razor / .razor.cs
    CreateConnectorDialog.razor / .razor.cs
  Store/Connectors/
    ConnectorState.cs / ConnectorFeature.cs
    ConnectorActions.cs
    ConnectorReducers.cs
    ConnectorEffects.cs
    IConnectorApiClient.cs / ConnectorApiClient.cs
  Models/Connectors/
    ConnectorCreateFormModel.cs

Beep.StreamingEvents.Web.ApiService/
  Endpoints/
    ConnectorEndpoints.cs
```

---

*← [Phase 16 — Final Polish](Phase-16-FinalPolish.md) | [Phase 18 — Geo-Replication](Phase-18-GeoReplication.md) →*
