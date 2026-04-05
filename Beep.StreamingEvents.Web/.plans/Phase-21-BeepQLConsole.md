# Phase 21 — BeepQL Console

> **Goal**: Interactive query console for BeepQL — a streaming query language that lets
> admins query topics, run ad-hoc analytics, explain query plans, and manage continuous
> (persistent) queries.  
> **Reference**: ksqlDB Editor / Flink SQL Console / Azure Data Explorer (KQL) web UI.  
> **Depends on**: Phase 02 (API), Phase 03 (State), Phase 05 (Topics).

---

## Core DTOs (from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`)

| DTO | Description |
|-----|-------------|
| `BeepQLQueryDto` | Query text, parameters, timeout, result format |
| `QueryResultDto` | Column names, rows (object[][]), row count, execution time |
| `QueryExplainDto` | Query plan tree, estimated cost, partitions touched |
| `ContinuousQueryDto` | Id, name, query text, status (Running/Paused/Failed), sink topic, created |

## Admin Methods (IStreamingAdminService)

**Ad-hoc Queries:**
- `ExecuteQueryAsync(dto, ct)` → `OperationResult<QueryResultDto>`
- `ExplainQueryAsync(dto, ct)` → `OperationResult<QueryExplainDto>`

**Continuous Queries:**
- `ListContinuousQueriesAsync(ct)` / `GetContinuousQueryAsync(id, ct)`
- `CreateContinuousQueryAsync(dto, ct)` / `DeleteContinuousQueryAsync(id, ct)`
- `PauseContinuousQueryAsync(id, ct)` / `ResumeContinuousQueryAsync(id, ct)`

---

## UI Wireframe

```
BeepQL Console
══════════════════════════════
[Query Editor] [Continuous Queries]  ← Tab nav

Query Editor
────────────────────────────────────────────
┌──────────────────────────────────────────────┐
│ SELECT topic, COUNT(*) AS msg_count          │
│ FROM messages                                │
│ WHERE timestamp > NOW() - INTERVAL '1 hour'  │
│ GROUP BY topic                               │
│ ORDER BY msg_count DESC                      │
└──────────────────────────────────────────────┘
 [▶ Execute]  [📊 Explain]  [💾 Save as Continuous]

Results (42 rows, 128ms)
────────────────────────────────────────────
topic          msg_count
orders         12,450
events         8,322
notifications  4,210
...

Explain Plan
────────────────────────────────────────────
┌─ Aggregate (GROUP BY topic)
│  Cost: 0.45  Partitions: 8
│  └─ Filter (timestamp > ...)
│     Cost: 0.12  Partitions: 8
│     └─ Scan (messages)
│        Cost: 0.08  Partitions: 8

Continuous Queries
────────────────────────────────────────────
Name             Query (preview)                  Sink Topic      Status    Actions
order-stats      SELECT topic, COUNT(*)...        order-agg       Running   [Pause] [Delete]
error-monitor    SELECT * WHERE level='ERROR'     error-alerts    Running   [Pause] [Delete]
daily-report     SELECT date_trunc('day',...      daily-stats     Paused    [Resume] [Delete]
                                              [+ Create from Editor]
```

---

## TODO Checklist

### 21-A — BeepQL Console Page

**Folder**: `Components/Pages/BeepQL/`

#### `BeepQLConsolePage.razor`
- [ ] `@page "/beepql"`
- [ ] `MudTabs`: Query Editor, Continuous Queries

#### `BeepQLConsolePage.razor.cs`
- [ ] `IState<BeepQLState>`, `IDispatcher`
- [ ] Query history in session state

---

### 21-B — Query Editor

#### `QueryEditor.razor`
- [ ] Multi-line text area with monospace font (future: syntax highlighting)
- [ ] `[▶ Execute]` → dispatch `ExecuteQueryAction`
- [ ] `[📊 Explain]` → dispatch `ExplainQueryAction`
- [ ] `[💾 Save as Continuous]` → opens `ContinuousQueryDialog` pre-filled
- [ ] History dropdown — last 20 queries (session storage)
- [ ] Query parameters panel (optional key-value pairs)
- [ ] Timeout selector: 5s, 30s, 60s, 5min

#### `QueryResultsGrid.razor`
- [ ] `MudTable` with dynamic columns from `QueryResultDto.Columns`
- [ ] Row count and execution time header
- [ ] Export buttons: CSV, JSON
- [ ] Empty state: "Run a query to see results"

#### `QueryExplainView.razor`
- [ ] Tree view of query plan (`QueryExplainDto`)
- [ ] Each node: operation type, estimated cost, partitions touched
- [ ] Color-coded cost (green < 0.5, yellow < 1.0, red ≥ 1.0)

---

### 21-C — Continuous Queries

#### `ContinuousQueryList.razor`
- [ ] `MudTable`: Name, Query (truncated), Sink Topic, Status chip, Actions
- [ ] Status chips: Running (green), Paused (amber), Failed (red)
- [ ] `[Pause]` / `[Resume]` / `[Delete]` actions
- [ ] `[+ Create]` → `ContinuousQueryDialog`
- [ ] Click row → detail view with full query text, metrics

#### `ContinuousQueryDialog.razor`
- [ ] `MudDialog` — Name (required), Query text (multiline), Sink Topic (select from existing)
- [ ] Pre-filled from editor when using "Save as Continuous"
- [ ] `[Cancel]` / `[Create]`

---

### 21-D — API Endpoints (ApiService)

#### `BeepQLEndpoints.cs` (partial)

**Ad-hoc:**
- [ ] `POST   /api/beepql/execute`                → `admin.ExecuteQueryAsync(dto, ct)`
- [ ] `POST   /api/beepql/explain`                 → `admin.ExplainQueryAsync(dto, ct)`

**Continuous Queries:**
- [ ] `GET    /api/beepql/continuous`               → `admin.ListContinuousQueriesAsync(ct)`
- [ ] `GET    /api/beepql/continuous/{id}`           → `admin.GetContinuousQueryAsync(id, ct)`
- [ ] `POST   /api/beepql/continuous`               → `admin.CreateContinuousQueryAsync(dto, ct)`
- [ ] `DELETE /api/beepql/continuous/{id}`           → `admin.DeleteContinuousQueryAsync(id, ct)`
- [ ] `POST   /api/beepql/continuous/{id}/pause`    → `admin.PauseContinuousQueryAsync(id, ct)`
- [ ] `POST   /api/beepql/continuous/{id}/resume`   → `admin.ResumeContinuousQueryAsync(id, ct)`
- [ ] All endpoints return `OperationResult<T>`

---

### 21-E — Fluxor State (Web.Web)

**Folder**: `Store/BeepQL/`

#### `BeepQLState.cs`
- [ ] `record BeepQLState(QueryResultDto? LastResult, QueryExplainDto? LastExplain, ImmutableList<ContinuousQueryDto> ContinuousQueries, ImmutableList<string> QueryHistory, bool IsExecuting, bool IsLoading, string? Error)`

#### `BeepQLActions.cs`, `BeepQLReducers.cs`, `BeepQLEffects.cs`
#### `IBeepQLApiClient.cs` + `BeepQLApiClient.cs`

---

### 21-F — Form Models (Web.Web)

**Folder**: `Models/BeepQL/`

- [ ] `QueryFormModel.cs` — `QueryText`, `TimeoutSeconds`, `Parameters` (Dictionary)
- [ ] `ContinuousQueryFormModel.cs` — `Name`, `QueryText`, `SinkTopic`

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Pages/BeepQL/
    BeepQLConsolePage.razor / .razor.cs
    QueryEditor.razor / QueryResultsGrid.razor / QueryExplainView.razor
    ContinuousQueryList.razor / ContinuousQueryDialog.razor
  Store/BeepQL/
    BeepQLState.cs / BeepQLFeature.cs / BeepQLActions.cs
    BeepQLReducers.cs / BeepQLEffects.cs
    IBeepQLApiClient.cs / BeepQLApiClient.cs
  Models/BeepQL/
    QueryFormModel.cs / ContinuousQueryFormModel.cs

Beep.StreamingEvents.Web.ApiService/
  Endpoints/
    BeepQLEndpoints.cs
```

---

*← [Phase 20 — Rate Limits & Quotas](Phase-20-RateLimitsQuotas.md) | [Phase 22 — Functions](Phase-22-Functions.md) →*
