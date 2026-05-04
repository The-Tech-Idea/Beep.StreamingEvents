# Phase 1 — Extract Shared Page Domain Services

> **Goal**: Every piece of logic that today lives inside a Razor page code-behind
> is moved into a dedicated, injectable C# service class.
> Pages become pure wiring: inject the service, call it, render the result.

---

## Problem statement (from audit)

| Duplication found | Where | Why it matters |
|-------------------|-------|----------------|
| `StartRefreshTimer()` + `PeriodicUpdateAsync()` | `Overview`, `MetricsDashboard` | Identical timer/CTS setup copy-pasted; diverge silently over time |
| Alert-rule loading + threshold sync | `Overview` (~80 lines) | Business logic mixed into UI lifecycle method |
| History series loading | `Overview` `RefreshHistorySeriesAsync()` | Complex async lock pattern belongs in a service |
| Widget preference R/W | `Overview` | localStorage concern embedded in a dashboard page |
| `TopicMetricRow` aggregation | `MetricsDashboard` | LINQ projection, not rendering |
| ClusterTopology graph + partition placement | `ClusterTopology.razor.cs` | Substantial algorithm in a page |
| MessageBrowser tailing loop | `MessageBrowser.razor.cs` | Long-running async loop with a `PeriodicTimer` |
| `LoadXxxAsync()` pattern | All list pages (5+) | Identical `_isLoading / _error / try-finally` pattern |
| Export flow | `TopicList`, `NodeList`, `TenantList`, `ConnectorList` | Copy-pasted `_isExporting` guard + `JS.InvokeVoidAsync` |

---

## New service classes to create

### 1.1 — `IPollingPageService` + `PollingPageService`

**File location**: `Services/PageServices/PollingPageService.cs`

**Responsibility**: owns the `System.Timers.Timer`, the `CancellationTokenSource`, the `_disposed` flag, and the `_secondsAgo` counter.  Pages inject it instead of creating their own.

```csharp
// Contracts
public interface IPollingPageService : IAsyncDisposable
{
    int SecondsSinceRefresh { get; }
    bool IsDisposed { get; }

    /// <summary>Start the 1-second UI-clock ticker and the data-refresh timer.</summary>
    void Start(Func<Task> onDataTick, Func<Task> onUiTick, TimeSpan dataInterval);

    /// <summary>Stop both timers and cancel the CTS.</summary>
    Task StopAsync();
}
```

**Pages that consume it**: `Overview`, `MetricsDashboard`

---

### 1.2 — `IListPageService<TItem>` base contract

**File location**: `Services/PageServices/ListPageService.cs`

**Responsibility**: encapsulates the loading-state + error pattern used by every list page.

```csharp
public interface IListPageService<TItem>
{
    bool IsLoading { get; }
    string? Error { get; }
    IReadOnlyList<TItem> Items { get; }

    Task LoadAsync(CancellationToken ct = default);
    Task RefreshAsync(CancellationToken ct = default);
    event Action? StateChanged;
}
```

**Note**: Each domain list page gets its own concrete service (`TopicsListService`, `ConnectorsListService`, etc.) that injects `IStreamingAdminClient` and implements this base behaviour once.

---

### 1.3 — `ExportPageService`

**File location**: `Services/PageServices/ExportPageService.cs`

**Responsibility**: the single place that calls `TableExportHelpers` + `JS.InvokeVoidAsync("fileDownloads.downloadText", ...)` for every page.

```csharp
public interface IExportPageService
{
    bool IsExporting { get; }
    Task ExportAsync<T>(
        string baseName,
        string extension,
        string contentType,
        IReadOnlyList<T> items,
        Func<IReadOnlyList<T>, string> serialize,
        string successMessage);
}
```

**Pages that consume it**: `TopicList`, `NodeList`, `TenantList`, `ConnectorList`, `ConsumerGroupList`, `MetricsDashboard`, `ObservabilityDashboard`

---

### 1.4 + 1.5 — Move timer into `PollingPageService`

**Files changed**: `Overview.razor.cs`, `MetricsDashboard.razor.cs`

Remove from each page:
- `private System.Timers.Timer? _refreshTimer;`
- `private readonly CancellationTokenSource _updateCts = new();`
- `private bool _disposed;`
- `private int _secondsAgo;`
- `StartRefreshTimer()` method
- `PeriodicUpdateAsync()` method
- `IAsyncDisposable` implementation for the above

Replace with:
```csharp
[Inject] private IPollingPageService Polling { get; set; } = default!;

protected override void OnInitialized()
{
    base.OnInitialized();
    Polling.Start(
        onDataTick: () => { if (ConnectivityState.Value.PollingEnabled) LoadData(); return Task.CompletedTask; },
        onUiTick: () => InvokeAsync(StateHasChanged),
        dataInterval: TimeSpan.FromMilliseconds(UiConstants.ChartRefreshMs));
    SubscribeToAction<SetPollingEnabledAction>(a => { if (a.Enabled) LoadData(); });
}
```

---

### 1.6 — `MetricsDomainService`

**File location**: `Services/Metrics/MetricsDomainService.cs`

Move out of `MetricsDashboard.razor.cs`:
- `TopicRows` computed property (LINQ aggregation over `CurrentMetrics`)
- `TopicMetricRow` record definition (currently defined inline at bottom of ObservabilityDashboard)

```csharp
public interface IMetricsDomainService
{
    IReadOnlyList<TopicMetricRow> BuildTopicRows(IReadOnlyList<StreamMetricDto> metrics);
}
```

---

### 1.7 — `AlertRulesDomainService`

**File location**: `Services/Alerts/AlertRulesDomainService.cs`

Move out of `Overview.razor.cs`:
- `LoadAlertRulesAsync()` (~25 lines)
- `SyncAlertThresholdDrafts()` 
- `GetAlertRule(DashboardAlertPreset preset)` lookup

```csharp
public interface IAlertRulesDomainService
{
    bool IsLoading { get; }
    string? Error { get; }
    IReadOnlyList<AlertRuleDto> Rules { get; }

    Task LoadAsync(CancellationToken ct = default);
    void SyncThresholdDrafts(Dictionary<string, double> drafts, IReadOnlyList<DashboardAlertPreset> presets);
    AlertRuleDto? FindRule(DashboardAlertPreset preset);
}
```

---

### 1.8 — `MetricsHistoryService`

**File location**: `Services/Metrics/MetricsHistoryService.cs`

Move out of `Overview.razor.cs`:
- `RefreshHistorySeriesAsync()` (~50 lines including `SemaphoreSlim` guard)
- `_historyRefreshLock = new SemaphoreSlim(1, 1)` ownership
- `_historyLoading`, `_historyError`, `_historyMessagesIn`, `_historyMessagesOut`

```csharp
public interface IMetricsHistoryService
{
    bool IsLoading { get; }
    string? Error { get; }
    MetricSeriesDto? MessagesIn { get; }
    MetricSeriesDto? MessagesOut { get; }

    Task RefreshAsync(string timeRangeKey, CancellationToken ct = default);
}
```

---

### 1.9 — `ClusterTopologyDomainService`

**File location**: `Services/Cluster/ClusterTopologyDomainService.cs`

Move out of `ClusterTopology.razor.cs`:
- Partition placement calculation logic
- Node colour/status mapping
- Any graph-building helpers

---

### 1.10 — `MessageTailingService`

**File location**: `Services/Messages/MessageTailingService.cs`

Move out of `MessageBrowser.razor.cs`:
- `RunTailingLoopAsync()` + `PeriodicTimer` ownership
- `StartTailingLoop()` / `StopTailingLoop()`
- `_tailingCts` ownership

```csharp
public interface IMessageTailingService : IAsyncDisposable
{
    bool IsTailing { get; }
    Task StartAsync(Func<bool, Task> onTick, CancellationToken ct = default);
    Task StopAsync();
}
```

---

### 1.11 — `DashboardPreferenceService`

**File location**: `Services/Dashboard/DashboardPreferenceService.cs`

Move out of `Overview.razor.cs`:
- `LoadWidgetPreferencesAsync()`
- `_widgetPreferences` state and ordering logic

```csharp
public interface IDashboardPreferenceService
{
    IReadOnlyList<OverviewWidgetPreference> Preferences { get; }
    Task LoadAsync(CancellationToken ct = default);
    Task SaveAsync(IReadOnlyList<OverviewWidgetPreference> prefs, CancellationToken ct = default);
}
```

---

### 1.12 — Register in `Program.cs`

```csharp
// Page domain services — scoped per Blazor circuit
builder.Services.AddScoped<IPollingPageService, PollingPageService>();
builder.Services.AddScoped<IExportPageService, ExportPageService>();
builder.Services.AddScoped<IMetricsDomainService, MetricsDomainService>();
builder.Services.AddScoped<IAlertRulesDomainService, AlertRulesDomainService>();
builder.Services.AddScoped<IMetricsHistoryService, MetricsHistoryService>();
builder.Services.AddScoped<IClusterTopologyDomainService, ClusterTopologyDomainService>();
builder.Services.AddScoped<IMessageTailingService, MessageTailingService>();
builder.Services.AddScoped<IDashboardPreferenceService, DashboardPreferenceService>();
```

---

## Execution order

```
1.1 → 1.2 → 1.3   (foundation services — no page changes yet)
1.4 + 1.5          (swap timers in Overview + MetricsDashboard)
1.6 + 1.7 + 1.8    (extract from Overview)
1.9                (ClusterTopology)
1.10               (MessageBrowser)
1.11               (Dashboard prefs)
1.12               (Program.cs registrations)
1.13               (build check)
```

---

## Definition of done for Phase 1

- No `System.Timers.Timer`, `PeriodicTimer`, `CancellationTokenSource`, or `SemaphoreSlim` field declared directly in a page code-behind.
- No method longer than ~15 lines of logic in a page code-behind.
- Build passes with zero errors.
- `Overview.razor.cs` < 100 lines.
- `MetricsDashboard.razor.cs` < 60 lines.

---

## Files affected

| File | Action |
|------|--------|
| `Components/Pages/Dashboard/Overview.razor.cs` | Remove timer/CTS/semaphore/history/alert logic; inject services |
| `Components/Pages/Metrics/MetricsDashboard.razor.cs` | Remove timer/CTS; inject services |
| `Components/Pages/Cluster/ClusterTopology.razor.cs` | Extract graph logic |
| `Components/Pages/Messages/MessageBrowser.razor.cs` | Extract tailing loop |
| `Services/PageServices/PollingPageService.cs` | **NEW** |
| `Services/PageServices/ListPageService.cs` | **NEW** |
| `Services/PageServices/ExportPageService.cs` | **NEW** |
| `Services/Metrics/MetricsDomainService.cs` | **NEW** |
| `Services/Metrics/MetricsHistoryService.cs` | **NEW** |
| `Services/Alerts/AlertRulesDomainService.cs` | **NEW** |
| `Services/Cluster/ClusterTopologyDomainService.cs` | **NEW** |
| `Services/Messages/MessageTailingService.cs` | **NEW** |
| `Services/Dashboard/DashboardPreferenceService.cs` | **NEW** |
| `Program.cs` | Add `AddScoped` registrations |
