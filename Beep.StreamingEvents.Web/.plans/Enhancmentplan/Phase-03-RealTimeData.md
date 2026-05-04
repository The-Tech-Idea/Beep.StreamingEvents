# Phase 3: Real-Time Data Accuracy (Overview Page)

**Status:** DONE | **Priority:** HIGH | **Estimate:** 16-24 hours | **Duration:** 2-3 days

---

## Goal

Fix the Overview page to show current, live data instead of stale/cached values. Ensure SignalR push events flow correctly to the UI.

---

## Current Architecture

### Data Flow
```
SignalR Hub → StreamingHubService → Fluxor Actions → Effects/Reducers → API (rehydrate when needed) → State → UI
```

### Components Involved
- `Overview.razor` — Uses `IState<ClusterState>` and `IState<MetricsState>`
- `ClusterEffects.cs` — Handles `LoadClusterAction` → `AdminClient.GetClusterSummaryAsync()`
- `MetricsEffects.cs` — Handles `LoadCurrentMetricsAction` → `AdminClient.GetCurrentMetricsAsync()`
- `AdminLayout.razor.cs` — Connects SignalR hub on init
- `StreamingHubService` — Subscribes to metrics, node status, DLQ alerts, schema alerts

### Validated Implementation Summary
1. `StreamingHubService` now remains the direct SignalR-to-Fluxor bridge and has focused dispatch coverage for metrics pushes, node-status pushes, and reconnect state transitions.
2. Overview mount, manual refresh, reconnect recovery, and throttled metrics-push rehydrates all dispatch fresh cluster/current-metrics loads.
3. Overview now has skeleton loaders, freshness indicators, connection-state feedback, and reconnect-safe subscription replay.
4. Focused validation now covers typed metrics routes, admin metrics runtime projection, and hub callback dispatch paths.

---

## 3.1 SignalR Push Integration

### Investigation Tasks
1. Trace `StreamingHubService` event handlers — do they dispatch Fluxor actions?
2. Check if `ClusterEffects` or `MetricsEffects` listen to SignalR events
3. Verify `LoadClusterAction` and `LoadCurrentMetricsAction` fire on page mount

### Required Fixes

#### Bridge SignalR to Fluxor
Create or update a SignalR event handler that dispatches Fluxor actions:
```csharp
// In StreamingHubService or a new SignalRHubListener
_hub.On<ClusterSummaryDto>("ClusterUpdated", summary =>
{
    _dispatcher.Dispatch(new ClusterUpdatedAction(summary));
});

_hub.On<StreamMetricDto[]>("MetricsUpdated", metrics =>
{
    _dispatcher.Dispatch(new MetricsPushedAction(metrics));
});
```

#### Ensure Actions Fire on Mount
In `Overview.razor.cs`, verify `OnInitialized()` dispatches:
```csharp
protected override void OnInitialized()
{
    base.OnInitialized();
    Dispatcher.Dispatch(new LoadClusterAction());
    Dispatcher.Dispatch(new LoadCurrentMetricsAction());
    StartRefreshTimer();
}
```

#### Fix RefreshNow
Ensure `RefreshNow()` dispatches fresh actions, not just `StateHasChanged`:
```csharp
private void RefreshNow()
{
    _lastRefresh = DateTime.Now;
    Dispatcher.Dispatch(new LoadClusterAction());
    Dispatcher.Dispatch(new LoadCurrentMetricsAction());
}
```

---

## 3.2 Real-Time Indicators

### Last Updated Timestamp
Add to `Overview.razor`:
```razor
<div class="d-flex align-center gap-2">
    <MudText Typo="Typo.caption" Color="@_freshnessColor">
        Last refresh: @_lastRefresh.ToString("HH:mm:ss") (@_secondsAgo>s ago)
    </MudText>
    <MudIconButton Icon="@Icons.Material.Filled.Refresh" OnClick="RefreshNow" />
</div>
```

Color coding:
- Green: < 5 seconds ago
- Yellow: 5-30 seconds ago
- Red: > 30 seconds ago

### SignalR Connection Status
Add a small indicator in the page header:
```razor
<MudChip T="string" Size="Size.Small" Color="@_signalRColor">
    @(_signalRConnected ? "Live" : "Disconnected")
</MudChip>
```

### Skeleton Loaders
Replace empty/zero values with skeleton loaders during initial load:
```razor
@if (ClusterState.Value.IsLoading && ClusterState.Value.Summary is null)
{
    <MudSkeleton Variant="Variant.Rectangular" Height="200px" />
}
```

### Auto-Reconnect
Add reconnection logic in `AdminLayout.razor.cs`:
```csharp
// On SignalR disconnect, attempt reconnect with exponential backoff
private async Task ReconnectSignalRAsync()
{
    var delay = TimeSpan.FromSeconds(1);
    for (var i = 0; i < 5; i++)
    {
        await Task.Delay(delay);
        try
        {
            await HubService.ConnectAsync(_cts.Token);
            return;
        }
        catch
        {
            delay *= 2;
        }
    }
}
```

---

## 3.3 API Layer Verification

### Verify End-to-End Data Flow
1. `StreamingAdminHttpClient.GetClusterSummaryAsync()` → correct URL?
2. `StreamingAdminService.GetClusterSummaryAsync()` → reads from correct storage?
3. Node runtime → same instance as API service?

### Common Issues
- API service may be wired to a separate in-memory instance
- `StreamingAdminService` may read from `InMemoryStorageProvider` while node uses `FileBasedStorageProvider`
- HTTP client base URL may be misconfigured

---

## Deliverables

- [x] Overview page shows live, current data
- [x] SignalR push events update UI in real-time
- [x] "Last updated" timestamp with color-coded freshness
- [x] SignalR connection status indicator
- [x] Skeleton loaders during initial data load
- [x] Auto-reconnect on SignalR disconnection
- [x] `RefreshNow()` triggers fresh API call
- [x] Data accuracy verified end-to-end (focused route/runtime/dispatch validation)

---

## Dependencies

- Phase 2 (File-Based Storage) should be completed first
- If API reads from in-memory while UI expects file data, data will appear stale

---

## Testing Plan

1. Start application, navigate to Overview
2. Verify initial data loads within 2 seconds
3. Create a topic via Topics page → verify it appears in Overview within 5 seconds
4. Disconnect network → verify "Disconnected" indicator appears
5. Reconnect network → verify auto-reconnect and data refresh
6. Leave page open for 5 minutes → verify data stays fresh (not stale)
7. Click refresh button → verify timestamp updates immediately
