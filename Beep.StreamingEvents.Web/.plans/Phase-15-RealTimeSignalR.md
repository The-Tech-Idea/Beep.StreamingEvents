# Phase 15 — Real-Time SignalR

> **Goal**: Implement a `StreamingHub` SignalR hub on the ApiService side and wire the typed
> `IStreamingHubClient` (from Web.Contracts) on the Blazor side. Push live metric updates,
> event tail streams, migration progress, DLQ alerts, and node status changes to subscribed
> dashboard pages without polling.  
> **Reference**: Confluent live-tail / Redpanda Console live messages / SignalR with Blazor Server best practices.  
> **Depends on**: Phase 02 (endpoints), Phase 04 (Dashboard), Phase 11 (Observability), Phase 12 (Storage).

---

## R3 Alignment Notes

> **Web.Contracts already defines** — Do **not** recreate:
> - `IStreamingHubClient` (7 push methods): `ReceiveMetricsSnapshot`, `ReceiveEventTailEntry`,
>   `ReceiveNodeStatusUpdate`, `ReceiveMigrationProgress`, `ReceiveDlqAlert`,
>   `ReceiveSchemaCompatAlert`, `ReceiveConsumerLagUpdate`
> - `HubGroupNames` — group string constants
> - 7 SignalR ViewModels: `MetricsSnapshotViewModel`, `EventTailEntryViewModel`,
>   `NodeStatusViewModel`, `MigrationProgressViewModel`, `DlqAlertViewModel`,
>   `SchemaCompatAlertViewModel`, `ConsumerLagUpdateViewModel`
>
> This phase implements:
> 1. **ApiService Hub** (`StreamingHub : Hub<IStreamingHubClient>`) — references Contracts types
> 2. **Background broadcasters** — poll coordinator and push to groups
> 3. **Blazor client service** (`StreamingHubService`) — connects, subscribes, dispatches Fluxor actions

---

## Architecture Overview

```
ApiService (Hub)                      Web.Web (Blazor)
─────────────────────                 ─────────────────────
StreamingHub                          StreamingHubService
  ├── JoinMetricsGroup()         ◄───   ConnectAsync()
  ├── JoinEventTailGroup(topic, part)   SubscribeToMetrics()
  ├── JoinNodeStatusGroup()             SubscribeToEventTail()
  ├── JoinMigrationGroup()             SubscribeToNodeStatus()
  └── LeaveGroup()                     SubscribeToMigration()
                                        Dispatch to Fluxor
Push to groups:
  MetricsUpdated        ──────────►  → PushMetricsUpdateAction
  EventReceived         ──────────►  → PushEventTailAction
  NodeStatusChanged     ──────────►  → PushNodeStatusAction
  MigrationProgress     ──────────►  → PushMigrationProgressAction
  DlqAlertFired         ──────────►  → PushDlqAlertAction
  SchemaCompatAlert     ──────────►  → PushSchemaAlertAction
```

---

## TODO Checklist

### 15-A — StreamingHub (ApiService)

**Folder**: `Hubs/` in `Beep.StreamingEvents.Web.ApiService`

#### `StreamingHub.cs`
- [ ] `public class StreamingHub : Hub<IStreamingHubClient>` (uses interface from `Web.Contracts`)
- [ ] One class, one file — Hub methods only
- [ ] Group names via `HubGroupNames` from `Web.Contracts` (not a local file)

#### `StreamingHub.Groups.cs` (partial)
- [ ] `JoinMetricsGroupAsync(CancellationToken ct)` → `Groups.AddToGroupAsync(ConnectionId, HubGroupNames.Metrics, ct)`
- [ ] `JoinEventTailAsync(string topic, int partition, CancellationToken ct)` → group `$"tail:{topic}:{partition}"`
- [ ] `JoinNodeStatusGroupAsync(CancellationToken ct)` → group `HubGroupNames.NodeStatus`
- [ ] `JoinMigrationGroupAsync(string migrationId, CancellationToken ct)` → group `$"migration:{migrationId}"`
- [ ] `JoinDlqAlertsGroupAsync(CancellationToken ct)` → group `HubGroupNames.DlqAlerts`
- [ ] `LeaveGroupAsync(string groupName, CancellationToken ct)` → `Groups.RemoveFromGroupAsync`
- [ ] `OnDisconnectedAsync(Exception? exception)` override — cleanup if needed

#### ~~`HubGroupNames.cs`~~ (REMOVED — R3)
> Already in `Web.Contracts.HubGroupNames`. Import:
> `Metrics`, `NodeStatus`, `DlqAlerts`, `SchemaAlerts`

---

### ~~15-B — Hub Client Interface~~ (REMOVED — R3)

> **R3 change**: `IStreamingHubClient` already defined in `Web.Contracts` with 7 push methods.
> Do **not** create a duplicate in ApiService. The `StreamingHub` class references it via
> `Hub<IStreamingHubClient>` with a `using` to `Beep.StreamingEvents.Web.Contracts`.
>
> Methods already defined:
> - `ReceiveMetricsSnapshot(MetricsSnapshotViewModel)`
> - `ReceiveEventTailEntry(EventTailEntryViewModel)`
> - `ReceiveNodeStatusUpdate(NodeStatusViewModel)`
> - `ReceiveMigrationProgress(MigrationProgressViewModel)`
> - `ReceiveDlqAlert(DlqAlertViewModel)`
> - `ReceiveSchemaCompatAlert(SchemaCompatAlertViewModel)`
> - `ReceiveConsumerLagUpdate(ConsumerLagUpdateViewModel)`

---

### 15-C — Push Broadcaster Services (ApiService background)

**Folder**: `Hubs/Broadcasters/` in `Beep.StreamingEvents.Web.ApiService`

#### `MetricsBroadcaster.cs`
- [ ] `BackgroundService` implementing `IHostedService`
- [ ] Every 3 seconds: pull metrics snapshot from coordinator, push to metrics group
- [ ] Uses `IHubContext<StreamingHub, IStreamingHubClient>`
- [ ] Respects `CancellationToken` from `ExecuteAsync(CancellationToken stoppingToken)`
- [ ] Only broadcasts if at least one client is in the metrics group (check via hub context)

#### `EventTailBroadcaster.cs`
- [ ] Subscribes to `IEventStreamingCoordinator` reactive stream
- [ ] For each event received: push `EventReceivedAsync` to `tail:{topic}:{partition}` group
- [ ] Filters events by registered topic/partition groups
- [ ] `BackgroundService` — subscribes on start, unsubscribes on stop

#### `NodeStatusBroadcaster.cs`
- [ ] Polls node status every 5 seconds
- [ ] Compares with previous snapshot — only broadcasts on change
- [ ] Pushes `NodeStatusChangedAsync` to `node-status` group

#### `DlqAlertBroadcaster.cs`
- [ ] Subscribes to DLQ depth events from coordinator
- [ ] Fires alert when DLQ depth exceeds configured threshold or message arrives
- [ ] Pushes `DlqAlertFiredAsync` to `dlq-alerts` group

---

### 15-D — Hub Registration (ApiService)

**File**: `Endpoints/SignalREndpoints.cs`
- [ ] `MapSignalRHubs(this WebApplication app)` extension method
- [ ] `app.MapHub<StreamingHub>("/hubs/streaming")`
- [ ] Add CORS for SignalR: allow Web.Web origin with credentials

**In `Program.cs`** (Phase 14 complement):
- [ ] `builder.Services.AddSignalR(options => { options.EnableDetailedErrors = app.Environment.IsDevelopment(); })`
- [ ] `builder.Services.AddHostedService<MetricsBroadcaster>()`
- [ ] `builder.Services.AddHostedService<EventTailBroadcaster>()`
- [ ] `builder.Services.AddHostedService<NodeStatusBroadcaster>()`
- [ ] `builder.Services.AddHostedService<DlqAlertBroadcaster>()`

---

### 15-E — StreamingHubService (Web.Web — client)

**Folder**: `Services/SignalR/` in `Beep.StreamingEvents.Web.Web`

#### `IStreamingHubService.cs`
- [ ] `ConnectAsync(CancellationToken ct)`
- [ ] `DisconnectAsync()`
- [ ] `SubscribeToMetrics()`
- [ ] `SubscribeToEventTail(string topic, int partition)`
- [ ] `UnsubscribeFromEventTail(string topic, int partition)`
- [ ] `SubscribeToNodeStatus()`
- [ ] `SubscribeToMigrationProgress(string migrationId)`
- [ ] `SubscribeToDlqAlerts()`
- [ ] `HubConnectionState ConnectionState { get; }`

#### `StreamingHubService.cs`
- [ ] `IStreamingHubService` implementation
- [ ] Uses `HubConnectionBuilder` — URL from `IConfiguration["ApiService:HubUrl"]` or service discovery
- [ ] Automatic reconnect: `.WithAutomaticReconnect(new[] { TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30) })`
- [ ] Registers `.On<MetricsSnapshotViewModel>("MetricsUpdated", OnMetricsUpdated)`
- [ ] Each `On<T>` handler calls `IDispatcher.Dispatch(new PushXxxAction(data))`
- [ ] Implements `IAsyncDisposable` — disposes `HubConnection` on dispose

---

### 15-F — SignalR Fluxor Integration (Web.Web)

Actions already declared in respective slices (Phase 03 setup). Add to each slice:

**Observability slice** (`ObservabilityActions.cs`):
- [ ] `PushMetricsUpdateAction(MetricsSnapshotViewModel Snapshot)` — handled in reducer
- [ ] `PushConsumerLagUpdateAction(ConsumerLagUpdateViewModel Update)`

**Dashboard/Node slice** (`ClusterActions.cs`):
- [ ] `PushNodeStatusAction(NodeStatusViewModel Status)`

**Storage slice** (`StorageActions.cs`):
- [ ] `PushMigrationProgressAction(MigrationProgressViewModel Progress)` — already in Phase 12

**Reliability slice** (`ReliabilityActions.cs`):
- [ ] `PushDlqAlertAction(DlqAlertViewModel Alert)`

**Consumer/Event slice** (`EventTailActions.cs`):
- [ ] `PushEventTailAction(EventTailEntryViewModel Entry)`

---

### 15-G — Event Tail Component (Web.Web)

**Folder**: `Components/Shared/EventTail/`

#### `EventTailStream.razor`
- [ ] `[Parameter] public string Topic { get; set; } = ""`
- [ ] `[Parameter] public int Partition { get; set; } = 0`
- [ ] Scrollable list of `EventTailEntryViewModel` — max 200 visible rows
- [ ] Auto-scroll to bottom toggle (checkbox)
- [ ] Pause/Resume button — pauses new entries without disconnecting
- [ ] Entry row: Offset (monospace), Timestamp, Key (truncated), Value preview (truncated JSON)
- [ ] Click row → expand full key + value with syntax highlight

#### `EventTailStream.razor.cs`
- [ ] `IState<EventTailState>`, `IDispatcher`, `IStreamingHubService`
- [ ] `OnInitializedAsync` → connect SignalR, call `SubscribeToEventTail(Topic, Partition)`
- [ ] `DisposeAsync` → `UnsubscribeFromEventTail(Topic, Partition)`
- [ ] `Paused { get; set; } = false` — when paused, buffer entries in `_buffer`, apply on resume
- [ ] `TrimOldEntries()` — keep max 200 entries in state list
- [ ] `implements IAsyncDisposable`

---

### 15-H — Real-Time Lag Badge Component

**Folder**: `Components/Shared/ConsumerGroups/`

#### `LiveLagBadge.razor`
- [ ] `[Parameter] public string GroupId { get; set; } = ""`
- [ ] Displays lag count with animated pulse when > 0
- [ ] Updates from `PushConsumerLagUpdateAction` via state
- [ ] Color: green (< 100), yellow (< 10,000), red (≥ 10,000)

#### `LiveLagBadge.razor.cs`
- [ ] `IState<ConsumerGroupState>` — reads group's lag from state
- [ ] Derived `CurrentLag` property

---

### 15-I — Connection Status Indicator (Web.Web)

**Folder**: `Components/Shared/Layout/`

#### `SignalRStatusBadge.razor`
- [ ] Shows SignalR connection status in nav bar
- [ ] States: Connected (green dot), Reconnecting (yellow spinner), Disconnected (red dot)
- [ ] Click → snackbar with last error message

#### `SignalRStatusBadge.razor.cs`
- [ ] Reads `IStreamingHubService.ConnectionState`
- [ ] Sets CSS class based on state enum
- [ ] Refresh state on `StateHasChanged` every 2 seconds (timer)

---

### 15-J — App Lifecycle Integration

**File**: `Components/App.razor.cs` (code-behind for App.razor)
- [ ] Inject `IStreamingHubService`
- [ ] `OnInitializedAsync` → `ConnectAsync()`
- [ ] `DisposeAsync` → `DisconnectAsync()`
- [ ] This ensures connection is alive for the entire Blazor session

---

### 15-K — ViewModels for Hub Messages

**Folder**: `Models/SignalR/` (shared between ApiService and Web.Web via Models project or duplicated)

- [ ] `EventTailEntryViewModel.cs` — `Offset`, `Timestamp`, `Key`, `Value`, `Headers`, `Topic`, `Partition`
- [ ] `NodeStatusViewModel.cs` — `NodeId`, `Role` (Leader/Follower), `IsHealthy`, `PartitionCount`
- [ ] `DlqAlertViewModel.cs` — `Topic`, `DlqDepth`, `ThresholdExceeded`, `Timestamp`
- [ ] `SchemaCompatAlertViewModel.cs` — `Subject`, `Version`, `CompatibilityLevel`, `ViolatedRule`
- [ ] `ConsumerLagUpdateViewModel.cs` — `GroupId`, `TopicPartitionLags[]`

---

## Verification Criteria

- [ ] Metrics dashboard updates every ~3 seconds without page interaction
- [ ] Event tail stream shows live messages as they are produced
- [ ] EventTailStream pause/resume works correctly (buffering then flush)
- [ ] SignalR reconnect automatically after simulated disconnect
- [ ] `SignalRStatusBadge` shows correct state (connected/reconnecting/disconnected)
- [ ] DLQ alert appears as snackbar/badge when DLQ depth threshold crossed
- [ ] Migration dialog shows real-time progress from SignalR push
- [ ] `LiveLagBadge` updates without full component re-render
- [ ] `IAsyncDisposable` implemented on all components that subscribe to hub
- [ ] No memory leaks: all `.On<T>` subscriptions removed on disconnect

---

## File Checklist

```
Beep.StreamingEvents.Web.ApiService/
  Hubs/
    StreamingHub.cs
    StreamingHub.Groups.cs
    HubGroupNames.cs
    IStreamingHubClient.cs
  Hubs/Broadcasters/
    MetricsBroadcaster.cs
    EventTailBroadcaster.cs
    NodeStatusBroadcaster.cs
    DlqAlertBroadcaster.cs
  Endpoints/
    SignalREndpoints.cs

Beep.StreamingEvents.Web.Web/
  Services/SignalR/
    IStreamingHubService.cs
    StreamingHubService.cs
  Components/Shared/EventTail/
    EventTailStream.razor
    EventTailStream.razor.cs
  Components/Shared/ConsumerGroups/
    LiveLagBadge.razor
    LiveLagBadge.razor.cs
  Components/Shared/Layout/
    SignalRStatusBadge.razor
    SignalRStatusBadge.razor.cs
  Components/
    App.razor.cs
  Models/SignalR/
    EventTailEntryViewModel.cs
    NodeStatusViewModel.cs
    DlqAlertViewModel.cs
    SchemaCompatAlertViewModel.cs
    ConsumerLagUpdateViewModel.cs
```

---

*← [Phase 14 — Aspire Orchestration](Phase-14-AspireOrchestration.md) | [Phase 16 — Final Polish](Phase-16-FinalPolish.md) →*
