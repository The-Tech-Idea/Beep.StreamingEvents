# Phase 11 — Observability

> **Goal**: Metrics dashboard with live updating charts, Prometheus-compatible export endpoint, per-topic/per-node
> metric drill-down, consumer lag heatmap, alert rules configuration, and OpenTelemetry trace viewer.  
> **Reference**: Redpanda Console Monitoring / Confluent Control Center Metrics / Grafana-style panels.  
> **Depends on**: Phase 02 (API endpoints), Phase 03 (State), Phase 15 (SignalR push feeds).

---

## R3 Alignment Notes

> **Core DTOs** — Use from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`:
> `MetricsDtos` — `MetricsSnapshotDto`, `TopicMetricDto`, `NodeMetricDto`, `AlertRuleDto`, etc.
> Do **not** create duplicate ViewModels for data transfer; only web-only chart VMs if needed.
>
> **Prometheus project** — `Beep.StreamingEvents.Prometheus` already exists as a separate project.
> `PrometheusExporter` / `PrometheusFormatter` are implemented there. The web endpoint
> simply delegates to this project; **do not recreate** formatting logic.
>
> **New admin methods** (IStreamingAdminService):
> - `GetMetricHistoryAsync(metricName, from, to, ct)`
> - `GetAvailableMetricsAsync(ct)`
> - `GetAlertHistoryAsync(from, to, ct)`
> - `GetLineageGraphAsync(ct)` / `GetTopicLineageAsync(topicName, ct)` (for data flow visualization)
>
> **OTel counters** — 10 canonical counters + 3 histograms already defined in core:
> `beep.messages.in`, `beep.messages.out`, `beep.consumer.lag`, `beep.errors`, `beep.bytes.in`,
> `beep.bytes.out`, `beep.partitions.active`, `beep.connections.active`, `beep.dlq.depth`, `beep.rebalance.count`,
> histograms: `beep.produce.latency`, `beep.consume.latency`, `beep.commit.latency`.
>
> **SignalR push** — `MetricsSnapshotViewModel` already in `Web.Contracts` (Phase 15).
>
> **No CQRS** — Endpoints call `IStreamingAdminService` directly (see Phase 02).

---

## UI Wireframe

```
Observability Dashboard
══════════════════════════════════════════════════════════════
Time Range: [Last 15m ▼]          [⟳ Auto-refresh: 5s ▼]

┌──────────────┐ ┌──────────────┐ ┌──────────────┐ ┌─────────────┐
│ Msg Rate In  │ │ Msg Rate Out │ │ Consumer Lag │ │ Error Rate  │
│  4,218 /sec  │ │  3,901 /sec  │ │    12,450    │ │   0.02%     │
│  ↑ +3%       │ │  ↑ +1%       │ │  ↓ improving │ │  ✓ normal   │
└──────────────┘ └──────────────┘ └──────────────┘ └─────────────┘

[Messages In/Out Rate ── chart ───────────────────────────]
[Consumer Lag Over Time ── chart ─────────────────────────]
[Partition Throughput Heatmap ────────────────────────────]

Topic Metrics              Lag    Rate In   Rate Out  Errors
───────────────────────────────────────────────────────────
orders                    1,200   2.1 MB/s  1.8 MB/s     0
payments                    450   0.5 MB/s  0.5 MB/s     1
events.dlq                   12    —         —            0
```

---

## TODO Checklist

### 11-A — Observability Dashboard Page

**Folder**: `Components/Pages/Observability/`

#### `ObservabilityDashboard.razor`
- [ ] `@page "/observability"`
- [ ] Time range selector (`MudSelect`: 5m, 15m, 1h, 6h, 24h, custom)
- [ ] Auto-refresh interval selector (off, 5s, 10s, 30s)
- [ ] Row of 4 KPI summary cards (Messages In/sec, Messages Out/sec, Total Consumer Lag, Error Rate)
- [ ] **Messages In/Out Rate** line chart (time series, dual-axis)
- [ ] **Consumer Lag Over Time** area chart (stacked by group)
- [ ] **Partition Throughput Heatmap** grid (topic × partition color squares)
- [ ] Topic Metrics table (bottom of page)
- [ ] Node Metrics table (switchable via `MudTabs`)

#### `ObservabilityDashboard.razor.cs`
- [ ] `IState<ObservabilityState>`, `IDispatcher`
- [ ] `OnInitializedAsync` → `LoadMetricsSnapshotAction`
- [ ] `Timer` for auto-refresh (disposed on `IAsyncDisposable`)
- [ ] `SetTimeRange(string range)` → dispatch `SetMetricsTimeRangeAction`
- [ ] `SetRefreshInterval(int seconds)` → restart timer
- [ ] `implements IAsyncDisposable` — cancels timer on dispose

---

### 11-B — Metrics Chart Components

**Folder**: `Components/Shared/Charts/`

#### `TimeSeriesChart.razor`
- [ ] `[Parameter] public string Title { get; set; } = ""`
- [ ] `[Parameter] public List<MetricSeriesViewModel> Series { get; set; } = new()`
- [ ] `[Parameter] public string YAxisLabel { get; set; } = ""`
- [ ] Uses `MudChart` (line type) or lightweight custom SVG chart
- [ ] Legend with series colors
- [ ] Empty state when no data

#### `TimeSeriesChart.razor.cs`
- [ ] Format Y-axis values with appropriate units (B/s, msg/s, ms)
- [ ] `MaxDataPoints` parameter — trim oldest on update

#### `LagAreaChart.razor`
- [ ] `[Parameter] public List<ConsumerGroupLagSeriesViewModel> Groups { get; set; } = new()`
- [ ] Stacked area chart — one area per consumer group
- [ ] Hover tooltip shows group name + lag value

#### `PartitionHeatmap.razor`
- [ ] `[Parameter] public List<PartitionThroughputViewModel> Partitions { get; set; } = new()`
- [ ] CSS grid — rows = topics, columns = partitions
- [ ] Cell color: green (low) → yellow → red (high throughput or lag)
- [ ] Hover cell → tooltip with exact values

#### `PartitionHeatmap.razor.cs`
- [ ] `GetCellColor(double value, double max)` — returns CSS class
- [ ] Max value computed dynamically from current data

---

### 11-C — Node Metrics Panel

**Folder**: `Components/Shared/Observability/`

#### `NodeMetricsPanel.razor`
- [ ] `[Parameter] public List<NodeMetricViewModel> Nodes { get; set; } = new()`
- [ ] Cards per node: CPU%, Heap MB, GC pauses, connections, ISR count
- [ ] Status icon per node (leader indicator)
- [ ] Sparkline for last 60 data points

#### `NodeMetricsPanel.razor.cs`
- [ ] `GetSparklineData(string nodeId)` — returns double[] from state
- [ ] Color thresholds: CPU > 80% = red, > 60% = yellow

---

### 11-D — Alert Rules Page

**Folder**: `Components/Pages/Observability/`

#### `AlertRulesPage.razor`
- [ ] `@page "/observability/alerts"`
- [ ] `MudTable` of configured alert rules: Name, Metric, Condition, Threshold, Status (active/muted), Last Fired
- [ ] `[+ Add Rule]` → `AlertRuleDialog`
- [ ] Toggle mute on rule row

#### `AlertRulesPage.razor.cs`
- [ ] Load `AlertRuleState` on init
- [ ] `ToggleMute(string ruleId)` → dispatch `ToggleAlertMuteAction`

#### `AlertRuleDialog.razor`
- [ ] Fields: Rule Name, Metric (select from enum), Operator (>, <, =), Threshold, Duration (e.g., "for 2 minutes"), Severity (Info/Warning/Critical)
- [ ] Preview condition as human-readable sentence

#### `AlertRuleDialog.razor.cs`
- [ ] `AlertRuleModel Model { get; set; } = new()`
- [ ] Submit → dispatch `CreateAlertRuleCommand`

---

### 11-E — Metrics Endpoints (ApiService)

**Folder**: `Endpoints/` in `Beep.StreamingEvents.Web.ApiService`

#### `MetricsEndpoints.cs` (partial)
- [ ] `GET /api/metrics/snapshot`       → `admin.GetMetricsSnapshotAsync(ct)` (JSON)
- [ ] `GET /api/metrics/topics`         → `admin.GetTopicMetricsAsync(ct)`
- [ ] `GET /api/metrics/nodes`          → `admin.GetNodeMetricsAsync(ct)`
- [ ] `GET /api/metrics/consumer-lag`   → `admin.GetConsumerLagAsync(ct)`
- [ ] `GET /api/metrics/history`        → `admin.GetMetricHistoryAsync(name, from, to, ct)` (R3)
- [ ] `GET /api/metrics/available`      → `admin.GetAvailableMetricsAsync(ct)` (R3)
- [ ] `GET /metrics`                    → Prometheus text exposition format
  - Delegates to `Beep.StreamingEvents.Prometheus.PrometheusExporter` (already implemented in R3)
  - Writes `text/plain; version=0.0.4`
- [ ] `GET  /api/alerts/rules`          → `admin.GetAlertRulesAsync(ct)`
- [ ] `GET  /api/alerts/history`        → `admin.GetAlertHistoryAsync(from, to, ct)` (R3)
- [ ] `POST /api/alerts/rules`          → `admin.CreateAlertRuleAsync(dto, ct)`
- [ ] `PATCH /api/alerts/rules/{id}/mute` → `admin.ToggleAlertMuteAsync(id, ct)`
- [ ] All endpoints return `OperationResult<T>` from core

---

### ~~11-F — CQRS Handlers~~ (REMOVED — R3)

> **R3 change**: No CQRS/MediatR. Endpoints in `MetricsEndpoints.cs` call
> `IStreamingAdminService` methods directly. All command/query handler files
> and `PrometheusFormatter.cs` are eliminated (formatting lives in the
> `Beep.StreamingEvents.Prometheus` project).

---

### 11-G — Fluxor State (Web.Web)

**Folder**: `Store/Observability/`

#### `ObservabilityState.cs`
- [ ] `record ObservabilityState(MetricsSnapshotViewModel? Snapshot, ImmutableList<TopicMetricViewModel> TopicMetrics, ImmutableList<NodeMetricViewModel> NodeMetrics, ImmutableList<ConsumerGroupLagViewModel> LagSeries, ImmutableList<AlertRuleViewModel> AlertRules, string TimeRange, bool IsLoading, string? Error)`

#### `ObservabilityActions.cs`
- [ ] `LoadMetricsSnapshotAction`, `LoadMetricsSnapshotSuccessAction`, `LoadMetricsSnapshotFailureAction`
- [ ] `LoadTopicMetricsAction`, `LoadTopicMetricsSuccessAction`
- [ ] `LoadNodeMetricsAction`, `LoadNodeMetricsSuccessAction`
- [ ] `LoadConsumerLagSeriesAction`, `LoadConsumerLagSeriesSuccessAction`
- [ ] `LoadAlertRulesAction`, `LoadAlertRulesSuccessAction`
- [ ] `SetMetricsTimeRangeAction`
- [ ] `CreateAlertRuleAction`, `ToggleAlertMuteAction`
- [ ] `PushMetricsUpdateAction` — from SignalR (Phase 15)

#### `ObservabilityReducers.cs` — pure reducers for all actions
#### `ObservabilityEffects.cs` — async effects calling `IObservabilityApiClient`

#### `IObservabilityApiClient.cs` + `ObservabilityApiClient.cs`
- [ ] Typed HTTP client for all `/api/metrics` and `/api/alerts` endpoints

---

### 11-H — Domain Models (Web.Web — chart models only)

> **R3 change**: Core DTOs (`MetricsSnapshotDto`, `TopicMetricDto`, `NodeMetricDto`, `AlertRuleDto`)
> exist in `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`. `MetricsSnapshotViewModel` is in
> `Web.Contracts`. Only create chart-specific presentation models here.

**Folder**: `Models/Observability/` in `Beep.StreamingEvents.Web.Web`

#### `MetricSeriesViewModel.cs`
- [ ] `Label`, `Color`, `DataPoints` (List of `{Timestamp, Value}`) — for chart rendering

#### `PartitionThroughputViewModel.cs`
- [ ] `TopicName`, `Partition`, `ThroughputBytesPerSec`, `LagCount` — for heatmap

#### `ConsumerGroupLagViewModel.cs`
- [ ] `GroupId`, `DataPoints` (List of `{Timestamp, Lag}`) — for area chart

#### `AlertRuleFormModel.cs` (form model for create/edit)
- [ ] Wraps `AlertRuleDto` fields for form validation

---

## Verification Criteria

- [ ] Metrics snapshot loads on page init and refreshes on timer
- [ ] Time range change dispatches action and chart data updates
- [ ] Prometheus `/metrics` endpoint returns valid text exposition format
- [ ] `TimeSeriesChart` renders with correct axis labels and legend
- [ ] `PartitionHeatmap` colors cells green/yellow/red based on value
- [ ] Alert rule dialog validates all fields before submit
- [ ] Mute toggle updates row status chip without full reload
- [ ] All chart components handle empty data state gracefully
- [ ] `IAsyncDisposable` implemented on dashboard page (timer disposal)
- [ ] One class per file; chart components are self-contained

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Pages/Observability/
    ObservabilityDashboard.razor
    ObservabilityDashboard.razor.cs
    AlertRulesPage.razor
    AlertRulesPage.razor.cs
    AlertRuleDialog.razor
    AlertRuleDialog.razor.cs
  Components/Shared/Charts/
    TimeSeriesChart.razor
    TimeSeriesChart.razor.cs
    LagAreaChart.razor
    PartitionHeatmap.razor
    PartitionHeatmap.razor.cs
  Components/Shared/Observability/
    NodeMetricsPanel.razor
    NodeMetricsPanel.razor.cs
  Store/Observability/
    ObservabilityState.cs
    ObservabilityFeature.cs
    ObservabilityActions.cs
    ObservabilityReducers.cs
    ObservabilityEffects.cs
    IObservabilityApiClient.cs
    ObservabilityApiClient.cs
  Models/Observability/
    MetricSeriesViewModel.cs
    PartitionThroughputViewModel.cs
    ConsumerGroupLagViewModel.cs
    AlertRuleFormModel.cs

Beep.StreamingEvents.Web.ApiService/
  Endpoints/
    MetricsEndpoints.cs
      ToggleAlertMuteCommand.cs
      ToggleAlertMuteCommandHandler.cs
  Helpers/
    PrometheusFormatter.cs
```

---

*← [Phase 10 — Tenant Management](Phase-10-TenantManagement.md) | [Phase 12 — Storage Admin](Phase-12-StorageAdmin.md) →*
