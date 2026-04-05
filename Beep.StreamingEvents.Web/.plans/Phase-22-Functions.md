# Phase 22 — Stream Functions

> **Goal**: Admin pages for deploying, monitoring, and managing serverless stream functions
> — code units that process messages in-flight (filter, transform, enrich, aggregate).  
> **Reference**: AWS Lambda Console / Azure Functions Portal / Flink Jobs UI.  
> **Depends on**: Phase 02 (API), Phase 03 (State), Phase 05 (Topics).

---

## Core DTOs (from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`)

| DTO | Description |
|-----|-------------|
| `StreamFunctionDto` | Id, name, runtime, source topic, sink topic, status, metrics |
| `FunctionDeployDto` | Name, runtime, code/package, source topic, sink topic, config |
| `FunctionStatusDto` | Id, status (Deploying/Running/Paused/Failed/Stopped), uptime, errors, throughput |
| `FunctionLogEntryDto` | Timestamp, level, message, function id |

## Admin Methods (IStreamingAdminService)

- `ListStreamFunctionsAsync(ct)` / `GetStreamFunctionAsync(id, ct)`
- `DeployStreamFunctionAsync(dto, ct)` → `OperationResult<StreamFunctionDto>`
- `StartStreamFunctionAsync(id, ct)` / `StopStreamFunctionAsync(id, ct)`
- `PauseStreamFunctionAsync(id, ct)` / `ResumeStreamFunctionAsync(id, ct)`
- `DeleteStreamFunctionAsync(id, ct)`
- `GetStreamFunctionStatusAsync(id, ct)` → `OperationResult<FunctionStatusDto>`
- `GetStreamFunctionLogsAsync(id, tail, ct)` → `OperationResult<IReadOnlyList<FunctionLogEntryDto>>`
- `UpdateStreamFunctionConfigAsync(id, config, ct)`

---

## UI Wireframe

```
Stream Functions
══════════════════════════════════════
Name             Runtime   Source → Sink         Status     Throughput  Actions
order-enrich     C#        orders → orders-full  Running    1,250/s    [⋮]
error-filter     Python    events → errors       Running      320/s    [⋮]
json-transform   C#        raw → parsed          Paused         0/s    [⋮]
audit-logger     C#        * → audit-log         Failed         0/s    [⋮]
                                              [+ Deploy Function]

─── Function: order-enrich ─────────────────
[Overview] [Logs] [Configuration]

Overview
  Status: ● Running   Uptime: 14h 23m   Errors (1h): 3
  Input:  orders (1,250 msg/s)
  Output: orders-full (1,248 msg/s)
  [Pause]  [Stop]  [Restart]

Logs (tail 100)
  2025-07-01 14:23:01  INFO   Processing batch 4521 (50 messages)
  2025-07-01 14:23:01  WARN   Enrichment timeout for order-8834
  2025-07-01 14:23:02  INFO   Batch 4521 complete (49 success, 1 retry)

Configuration
  Runtime: C# (.NET 10)   Memory: 256 MB   Timeout: 30s
  Environment Variables: DB_CONNECTION=***   ENRICH_URL=https://...
  [Edit Configuration]
```

---

## TODO Checklist

### 22-A — Functions List Page

**Folder**: `Components/Pages/Functions/`

#### `FunctionsPage.razor`
- [ ] `@page "/functions"`
- [ ] `MudTable`: Name, Runtime, Source → Sink, Status chip, Throughput, Actions
- [ ] Status chips: Deploying (blue pulse), Running (green), Paused (amber), Failed (red), Stopped (grey)
- [ ] `[+ Deploy Function]` → `DeployFunctionDialog`
- [ ] Click row → navigate to detail page

#### `FunctionsPage.razor.cs`
- [ ] `IState<FunctionsState>`, `IDispatcher`
- [ ] `OnInitializedAsync` → dispatch `LoadFunctionsAction`
- [ ] Auto-refresh status via SignalR push

---

### 22-B — Function Detail Page

#### `FunctionDetailPage.razor`
- [ ] `@page "/functions/{Id}"`
- [ ] `MudTabs`: Overview, Logs, Configuration
- [ ] Header: function name + status chip + action buttons

#### Overview Tab
- [ ] Status card: status, uptime, error count (1h)
- [ ] Input/output throughput gauges
- [ ] Action buttons: `[Pause]` / `[Resume]` / `[Stop]` / `[Start]` / `[Restart]`

#### Logs Tab (`FunctionLogsViewer.razor`)
- [ ] Tail selector: 50 / 100 / 500
- [ ] Auto-scroll log list with level color coding (INFO=default, WARN=amber, ERROR=red)
- [ ] Search/filter within logs
- [ ] `[🔄 Refresh]` button

#### Configuration Tab (`FunctionConfigEditor.razor`)
- [ ] Read-only display: Runtime, Memory, Timeout, Environment variables (masked)
- [ ] `[Edit Configuration]` → `FunctionConfigDialog`

---

### 22-C — Deploy Function Dialog

#### `DeployFunctionDialog.razor`
- [ ] `MudDialog`
- [ ] Name (required), Runtime selector (C#, Python, JavaScript)
- [ ] Source Topic (select), Sink Topic (select)
- [ ] Code/Package upload or inline editor (for small functions)
- [ ] Environment variables: key-value editor
- [ ] Memory limit, Timeout
- [ ] `[Cancel]` / `[Deploy]`

#### `FunctionConfigDialog.razor`
- [ ] `MudDialog` — Edit environment variables, memory, timeout
- [ ] `[Cancel]` / `[Save]`

---

### 22-D — API Endpoints (ApiService)

#### `FunctionEndpoints.cs` (partial)

- [ ] `GET    /api/functions`                     → `admin.ListStreamFunctionsAsync(ct)`
- [ ] `GET    /api/functions/{id}`                 → `admin.GetStreamFunctionAsync(id, ct)`
- [ ] `POST   /api/functions`                     → `admin.DeployStreamFunctionAsync(dto, ct)`
- [ ] `DELETE /api/functions/{id}`                 → `admin.DeleteStreamFunctionAsync(id, ct)`
- [ ] `POST   /api/functions/{id}/start`           → `admin.StartStreamFunctionAsync(id, ct)`
- [ ] `POST   /api/functions/{id}/stop`            → `admin.StopStreamFunctionAsync(id, ct)`
- [ ] `POST   /api/functions/{id}/pause`           → `admin.PauseStreamFunctionAsync(id, ct)`
- [ ] `POST   /api/functions/{id}/resume`          → `admin.ResumeStreamFunctionAsync(id, ct)`
- [ ] `GET    /api/functions/{id}/status`           → `admin.GetStreamFunctionStatusAsync(id, ct)`
- [ ] `GET    /api/functions/{id}/logs?tail={n}`    → `admin.GetStreamFunctionLogsAsync(id, tail, ct)`
- [ ] `PUT    /api/functions/{id}/config`           → `admin.UpdateStreamFunctionConfigAsync(id, config, ct)`
- [ ] All endpoints return `OperationResult<T>`

---

### 22-E — Fluxor State (Web.Web)

**Folder**: `Store/Functions/`

#### `FunctionsState.cs`
- [ ] `record FunctionsState(ImmutableList<StreamFunctionDto> Functions, StreamFunctionDto? SelectedFunction, FunctionStatusDto? SelectedStatus, ImmutableList<FunctionLogEntryDto> Logs, bool IsLoading, string? Error)`

#### `FunctionsActions.cs`, `FunctionsReducers.cs`, `FunctionsEffects.cs`
#### `IFunctionsApiClient.cs` + `FunctionsApiClient.cs`

---

### 22-F — Form Models (Web.Web)

**Folder**: `Models/Functions/`

- [ ] `DeployFunctionFormModel.cs` — `Name`, `Runtime`, `SourceTopic`, `SinkTopic`, `CodeBase64`, `EnvironmentVars` (Dictionary), `MemoryMB`, `TimeoutSeconds`
- [ ] `FunctionConfigFormModel.cs` — `EnvironmentVars`, `MemoryMB`, `TimeoutSeconds`

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Pages/Functions/
    FunctionsPage.razor / .razor.cs
    FunctionDetailPage.razor / .razor.cs
    FunctionLogsViewer.razor / FunctionConfigEditor.razor
    DeployFunctionDialog.razor / FunctionConfigDialog.razor
  Store/Functions/
    FunctionsState.cs / FunctionsFeature.cs / FunctionsActions.cs
    FunctionsReducers.cs / FunctionsEffects.cs
    IFunctionsApiClient.cs / FunctionsApiClient.cs
  Models/Functions/
    DeployFunctionFormModel.cs / FunctionConfigFormModel.cs

Beep.StreamingEvents.Web.ApiService/
  Endpoints/
    FunctionEndpoints.cs
```

---

*← [Phase 21 — BeepQL Console](Phase-21-BeepQLConsole.md) | [Phase 23 — Encryption Keys](Phase-23-EncryptionKeys.md) →*
