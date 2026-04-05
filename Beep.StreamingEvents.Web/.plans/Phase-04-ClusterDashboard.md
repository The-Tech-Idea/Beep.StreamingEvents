# Phase 04 — Cluster Dashboard (Overview Page)

> **Goal**: Implement the main landing dashboard showing overall cluster health, node topology, and top-level streaming metrics — the equivalent of Kafka UI's "Brokers" overview or Confluent Control Center's "Home".  
> **Output**: `Overview.razor` + code-behind, `ClusterStatusBadge`, `MetricCard`, `NodeCard` shared components.  
> **Depends on**: Phase 00 (MudBlazor layout), Phase 01 (DTO access), Phase 02 (API endpoints), Phase 03 (Fluxor store).

---

## R3 Alignment Notes

- **DTOs from core**: `ClusterSummaryDto`, `NodeSummaryDto`, `NodeDetailDto` — use via `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`
- **New admin methods available**: `GetIsrStatusAsync`, `GetNodeDetailAsync`, `DrainNodeAsync`
- **New Metrics**: `GetAvailableMetricsAsync`, `GetMetricHistoryAsync`, `GetAlertHistoryAsync`
- **Enhanced cluster view**: Consider ISR status widget (in-sync replicas) and alert history panel
- **New nav items**: Dashboard may link to new R3 pages (Connectors, Functions, Query, etc.)

## UI Wireframe

```
┌─────────────────────────────────────────────────────────────────┐
│  ● Cluster: beep-cluster-1    Leader: node-abc    3 nodes       │
├──────────┬──────────┬──────────┬──────────┬────────────────────┤
│ Topics   │ Partitions│ Consumer │ Messages │ Bytes In/s         │
│   42     │    126    │ Groups 8 │  /s 12k  │  2.4 MB/s          │
├──────────┴──────────┴──────────┴──────────┴────────────────────┤
│  NODE TOPOLOGY                                                  │
│  ┌──────────────┐  ┌──────────────┐  ┌──────────────┐         │
│  │ node-abc     │  │ node-def     │  │ node-ghi     │         │
│  │ LEADER ★    │  │ Follower     │  │ Follower     │         │
│  │ ● Running   │  │ ● Running   │  │ ⚠ Degraded  │         │
│  │ 42 partitions│  │ 42 partitions│  │ 42 partitions│         │
│  └──────────────┘  └──────────────┘  └──────────────┘         │
├─────────────────────────────────────────────────────────────────┤
│  THROUGHPUT (last 5 min)   [MudBlazor MudChart line/area]       │
│  Messages In/s ─── Messages Out/s ───                           │
└─────────────────────────────────────────────────────────────────┘
```

---

## TODO Checklist

### 04-A — Shared Reusable Components

**Folder**: `Web.Web/Components/Shared/`

#### `MetricCard.razor` + `MetricCard.razor.cs`
- [ ] Inputs: `string Title`, `string Value`, `string? Unit`, `string? Icon`, `Color Color`
- [ ] Renders a `MudPaper` card with large number + subtitle
- [ ] Supports optional trend arrow (up/down/neutral)

#### `StatusBadge.razor` + `StatusBadge.razor.cs`
- [ ] Input: `string Status`
- [ ] Maps `Running → MudChip Green`, `Degraded → Yellow`, `Stopped → Red`, `Unknown → Grey`

#### `NodeCard.razor` + `NodeCard.razor.cs`
- [ ] Input: `NodeSummaryDto Node`
- [ ] Displays: node id, role (with star ★ if Leader), status badge, uptime, partition count
- [ ] Click → navigates to node detail (future phase)

#### `ClusterStatusBadge.razor` + `ClusterStatusBadge.razor.cs`
- [ ] Subscribes to `ClusterState` via `@inherits FluxorComponent`
- [ ] Shows cluster id + leader pill + healthy/degraded dot in the app bar
- [ ] Dispatches `LoadClusterAction` on first render if state is empty

#### `ThroughputChart.razor` + `ThroughputChart.razor.cs`
- [ ] Input: `MetricSeriesDto? MessagesIn`, `MetricSeriesDto? MessagesOut`
- [ ] Renders `ApexChart` area/spline with two series
- [ ] Axis: time (x), msg/s (y)
- [ ] Refreshes when input parameters change

### 04-B — Overview Page

**Folder**: `Web.Web/Components/Pages/Dashboard/`

#### `Overview.razor`
```razor
@page "/"
@layout AdminLayout
@inherits FluxorComponent
<PageTitle>Overview — Beep Streaming Admin</PageTitle>

<MudText Typo="Typo.h4" Class="mb-4">Cluster Overview</MudText>

@if (ClusterState.Value.IsLoading)
{
    <MudProgressLinear Indeterminate="true" />
}
else if (ClusterState.Value.Error is not null)
{
    <MudAlert Severity="Severity.Error">@ClusterState.Value.Error</MudAlert>
}
else
{
    <!-- summary metric cards row -->
    <!-- node cards row -->
    <!-- throughput chart -->
}
```

#### `Overview.razor.cs` (code-behind)
- [ ] `@inherits FluxorComponent`
- [ ] Inject `IState<ClusterState>`, `IState<MetricsState>`, `IDispatcher`
- [ ] `OnInitialized` → dispatch `LoadClusterAction` + `LoadCurrentMetricsAction`
- [ ] Auto-refresh timer: every `UiConstants.ChartRefreshMs` dispatch `LoadCurrentMetricsAction`
- [ ] `IDisposable` — stop timer on dispose

```csharp
// Overview.razor.cs
namespace Beep.StreamingEvents.Web.Web.Components.Pages.Dashboard;

public sealed partial class Overview : FluxorComponent, IAsyncDisposable
{
    [Inject] private IState<ClusterState>  ClusterState  { get; set; } = default!;
    [Inject] private IState<MetricsState>  MetricsState  { get; set; } = default!;
    [Inject] private IDispatcher           Dispatcher    { get; set; } = default!;

    private System.Timers.Timer? _refreshTimer;
    private bool _disposed;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Dispatcher.Dispatch(new LoadClusterAction());
        Dispatcher.Dispatch(new LoadCurrentMetricsAction());
        StartRefreshTimer();
    }

    private void StartRefreshTimer()
    {
        _refreshTimer = new System.Timers.Timer(UiConstants.ChartRefreshMs);
        _refreshTimer.Elapsed += (_, _) =>
        {
            Dispatcher.Dispatch(new LoadCurrentMetricsAction());
            InvokeAsync(StateHasChanged);
        };
        _refreshTimer.Start();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _refreshTimer?.Dispose();
    }
}
```

### 04-C — Metric Card Data Binding

- [ ] Map `ClusterSummaryDto` fields to `MetricCard` inputs:
  - Topics: `Summary.TopicCount`
  - Partitions: `Summary.TotalPartitions`
  - Consumer Groups: from metrics
  - Messages/s In: `Summary.MessagesInPerSec`
  - Bytes In/s: `Summary.BytesInPerSec` (formatted)
- [ ] Format helper: `static string FormatBytes(long bytes)` → "2.4 MB/s"
- [ ] Format helper: `static string FormatCount(long count)` → "12.3k", "1.2M"

### 04-D — Route Registration

- [ ] `Overview.razor` `@page "/"` is only home route
- [ ] Delete or redirect `Home.razor` (generated default)

---

## Target File List

| File | Action |
|------|--------|
| `Components/Shared/MetricCard.razor` | Create |
| `Components/Shared/MetricCard.razor.cs` | Create |
| `Components/Shared/StatusBadge.razor` | Create |
| `Components/Shared/StatusBadge.razor.cs` | Create |
| `Components/Shared/NodeCard.razor` | Create |
| `Components/Shared/NodeCard.razor.cs` | Create |
| `Components/Shared/ClusterStatusBadge.razor` | Create |
| `Components/Shared/ClusterStatusBadge.razor.cs` | Create |
| `Components/Shared/ThroughputChart.razor` | Create |
| `Components/Shared/ThroughputChart.razor.cs` | Create |
| `Components/Pages/Dashboard/Overview.razor` | Create |
| `Components/Pages/Dashboard/Overview.razor.cs` | Create |
| `Components/Pages/Home.razor` | Delete / redirect to "/" |

---

## Verification Criteria

1. `dotnet build Web.Web` → **0 errors**
2. Navigating to `/` shows Overview page (not Blazor default counter/weather)
3. `LoadClusterAction` is dispatched on load — visible in Redux DevTools
4. Node cards render for each node in `ClusterState.Nodes`
5. `ThroughputChart` renders without crash when metrics are loading
6. `ClusterStatusBadge` appears in app bar
7. Timer fires every 2s and updates metrics state (visible via Redux DevTools)
8. Disposing navigating away stops the timer (no memory leaks)
