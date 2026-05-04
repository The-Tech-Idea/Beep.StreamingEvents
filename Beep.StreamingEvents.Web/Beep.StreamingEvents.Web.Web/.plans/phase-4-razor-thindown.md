# Phase 4 — Thin Razor Pages (Wire-Up Pass)

> **Goal**: Every page code-behind is reduced to its irreducible minimum —
> `[Inject]` properties, lifecycle hooks that call services, and UI event handlers
> that dispatch Fluxor actions or call domain services.
>
> **Rule**: No code-behind method may contain more than ~10 lines of domain logic.
> If it does, that logic belongs in a service from Phases 1–3.

---

## Pre-conditions

- Phase 1 complete — all domain services exist and are registered.
- Phase 2 complete — `IControllableService` implemented on hub + polling services.
- Phase 3 complete — no stray primitives in pages; column registry + breadcrumb factory exist.

---

## Target shape for every page code-behind

```csharp
// ALLOWED in a page code-behind
[Inject] private IMyDomainService DomainService { get; set; } = default!;
[Inject] private IDispatcher Dispatcher { get; set; } = default!;
[Inject] private IState<MyFeatureState> MyState { get; set; } = default!;

protected override void OnInitialized()
{
    base.OnInitialized();
    SubscribeToAction<SomeAction>(a => InvokeAsync(StateHasChanged));
}

protected override async Task OnAfterRenderAsync(bool firstRender)
{
    if (!firstRender) return;
    await DomainService.LoadAsync();   // one line, delegate to service
}

private async Task OnRefreshClicked() =>
    await DomainService.RefreshAsync();

private void OnCreateClicked() =>
    Dispatcher.Dispatch(new OpenCreateDialogAction());
```

---

## Pages to thin

### 4.1 — `Overview.razor.cs`

**Current size** (estimated): ~250 lines

**Injections after thindown**:
```csharp
[Inject] IPollingPageService        Polling          { get; set; }
[Inject] IAlertRulesDomainService   AlertRules       { get; set; }
[Inject] IMetricsHistoryService     MetricsHistory   { get; set; }
[Inject] IDashboardPreferenceService DashboardPrefs  { get; set; }
[Inject] IState<ConnectivityState>  ConnectivityState { get; set; }
```

**Methods to delete** (moved to services in Phase 1):
- `StartRefreshTimer()`
- `PeriodicUpdateAsync()`
- `RefreshHistorySeriesAsync()` (→ `MetricsHistory.RefreshAsync()`)
- `LoadAlertRulesAsync()` (→ `AlertRules.LoadAsync()`)
- `SyncAlertThresholdDrafts()` (→ `AlertRules.SyncThresholdDrafts()`)
- `LoadWidgetPreferencesAsync()` (→ `DashboardPrefs.LoadAsync()`)

**What remains**:
- `OnInitialized`: call `Polling.Start(...)` + subscribe to actions
- `OnAfterRenderAsync(firstRender)`: call `DashboardPrefs.LoadAsync()`; gate data calls
- UI event handlers: `OnWidgetMoved()`, `OnAlertThresholdChanged()` → one-liner delegations

**Target size**: ~60 lines

---

### 4.2 — `MetricsDashboard.razor.cs`

**Current size** (estimated): ~180 lines

**Injections after thindown**:
```csharp
[Inject] IPollingPageService   Polling       { get; set; }
[Inject] IMetricsDomainService MetricsDomain { get; set; }
```

**Methods to delete**:
- `StartRefreshTimer()`
- `PeriodicUpdateAsync()`
- `TopicRows` computed property (→ `MetricsDomain.BuildTopicRows(...)`)

**What remains**:
- `OnInitialized`: `Polling.Start(...)` + subscribe to `SetPollingEnabledAction`
- `LoadData()`: one-liner dispatching `LoadCurrentMetricsAction`
- UI handlers for chart range/filter selection

**Target size**: ~50 lines

---

### 4.3 — `ClusterTopology.razor.cs`

**Injections after thindown**:
```csharp
[Inject] IClusterTopologyDomainService TopologyDomain { get; set; }
```

**Methods to delete**:
- Any partition-placement calculations
- Node colour / status mapping helpers
- Graph-building loops

**What remains**:
- Load trigger: `await TopologyDomain.LoadAsync()`
- Render helpers that take from `TopologyDomain` outputs and return a CSS class or display string (pure, no logic)

**Target size**: ~40 lines

---

### 4.4 — `MessageBrowser.razor.cs`

**Injections after thindown**:
```csharp
[Inject] IMessageTailingService TailingService { get; set; }
```

**Methods to delete**:
- `RunTailingLoopAsync()`
- `StartTailingLoop()` / `StopTailingLoop()` inline logic
- Breadcrumb construction (→ `BreadcrumbFactory.MessageBrowser(...)`)

**What remains**:
- `OnAfterRenderAsync(firstRender)`: set breadcrumbs via `BreadcrumbFactory`, call `TailingService.StartAsync(...)`
- `OnTopicChanged(string t)`: `await TailingService.StopAsync(); await TailingService.StartAsync(...)`
- `OnDispose`: `await TailingService.StopAsync()`

**Target size**: ~45 lines

---

### 4.5 — `ConnectorList.razor.cs`

**Methods to delete**:
- Inline state-machine: `if connector.State == Running → pause else → start` logic
- `_connectorActionInProgress` tracking

**Delegates to**:
- New `IConnectorDomainService` (or `IListPageService<ConnectorDto>` + action helpers on `IStreamingAdminClient`)

**What remains**:
- Load / Refresh via service
- Dialog open → await result → reload (standard pattern)
- One-liner: `OnStartClicked(id)` → `await ConnectorDomain.StartConnectorAsync(id)`

---

### 4.6 — `TopicList.razor.cs`

**Methods to delete**:
- Bulk-selection bookkeeping fields + update logic
- Export method (→ `ExportPageService`)
- Column array (→ `TopicColumnRegistry`)

**What remains**:
- `ServerReload(TableState, CancellationToken)` → delegate to `IListPageService<TopicDto>`
- `OnExportClicked()` → `await Export.ExportAsync(..., TopicColumnRegistry.Columns)`
- Dialog actions (one-liner each)

---

### 4.7 — `TenantList.razor.cs`

**Methods to delete**:
- Confirm-dialog + suspend/activate inline blocks
- Export method

**Delegates to**:
- `ITenantDomainService.SuspendTenantAsync / ActivateTenantAsync`
- `ExportPageService`
- `TenantColumnRegistry`

---

### 4.8 — `ObservabilityDashboard.razor.cs`

**Methods to delete**:
- Chart-data projection helpers
- Any LINQ transform that builds series for chart components

**Delegates to**:
- `IObservabilityDomainService.GetChartSeries(TimeRange)` (new Phase 1 service if needed)

**What remains**:
- Dispatch `LoadObservabilitySnapshotAction` on user-triggered refresh (polling-enabled gate)
- `SetRefreshInterval` → start/stop timer via `PollingPageService`
- Bind chart components to transformed data from Fluxor state (or domain service output)

---

### 4.9 — Rule check: no method > 10 lines of domain logic

After all page thindowns are complete, scan for violations:

```bash
# Review any code-behind method with many lines
grep -rn -A 15 "private.*Async\|private.*void\|protected override" \
    Components/Pages/ --include="*.razor.cs"
```

Anything with complex logic (loops, conditionals spanning > 5 lines, LINQ projections) is a candidate for extraction.

---

### 4.10 — Final build + smoke test

1. `dotnet build Beep.StreamingEvents.Web.sln` — zero errors.
2. Navigate to each page in the running app (or use `Beep.StreamingEvents.Testing` stubs).
3. Confirm:
   - Dashboard pages do not auto-call API when `PollingEnabled = false`.
   - Timer-driven updates work after `PollingPageService.StartAsync()`.
   - Connector start/pause/stop works from `ConnectorList`.
   - Topic export produces a valid CSV.
   - Breadcrumbs appear correctly on `TopicDetail` and `MessageBrowser`.
   - Admin → Services: Start / Suspend / Resume / Stop all work for hub.

---

## Definition of done for Phase 4

- Zero page code-behind file exceeds 120 lines.
- No code-behind method contains more than 10 lines of domain logic.
- Zero `new SomeService()` in any page.
- Zero `System.Timers.Timer`, `SemaphoreSlim`, `CancellationTokenSource` **field** in any page.
- Build: zero errors.
- Smoke test passes all 10 checks above.

---

## Summary: pages → service mapping

| Page | Primary domain service(s) |
|------|--------------------------|
| `Overview` | `PollingPageService`, `AlertRulesDomainService`, `MetricsHistoryService`, `DashboardPreferenceService` |
| `MetricsDashboard` | `PollingPageService`, `MetricsDomainService` |
| `ClusterTopology` | `ClusterTopologyDomainService` |
| `MessageBrowser` | `MessageTailingService`, `BreadcrumbFactory` |
| `ConnectorList` | `IStreamingAdminClient` (via `IListPageService`), `ExportPageService`, `ConnectorColumnRegistry` |
| `TopicList` | `IListPageService<TopicDto>`, `ExportPageService`, `TopicColumnRegistry` |
| `TenantList` | `IListPageService<TenantDto>`, `ExportPageService`, `TenantColumnRegistry` |
| `ObservabilityDashboard` | `PollingPageService`, `ObservabilityDomainService` |
| `TopicDetail` | `BreadcrumbFactory.TopicDetail` |
| `ConnectorDetail` | `BreadcrumbFactory.ConnectorDetail` |

---

## Files affected

| File | Action |
|------|--------|
| `Components/Pages/Dashboard/Overview.razor.cs` | Remove ~190 lines of domain logic |
| `Components/Pages/Metrics/MetricsDashboard.razor.cs` | Remove ~130 lines |
| `Components/Pages/Cluster/ClusterTopology.razor.cs` | Remove graph logic |
| `Components/Pages/Messages/MessageBrowser.razor.cs` | Remove tailing loop |
| `Components/Pages/Connectors/ConnectorList.razor.cs` | Remove state-machine inline |
| `Components/Pages/Messaging/TopicList.razor.cs` | Remove export + column defs |
| `Components/Pages/Tenants/TenantList.razor.cs` | Remove confirm + export |
| `Components/Pages/Observability/ObservabilityDashboard.razor.cs` | Remove chart helpers |
| `Components/Pages/Messaging/TopicDetail.razor.cs` | Use `BreadcrumbFactory` |
| `Components/Pages/Connectors/ConnectorDetail.razor.cs` | Use `BreadcrumbFactory` |
