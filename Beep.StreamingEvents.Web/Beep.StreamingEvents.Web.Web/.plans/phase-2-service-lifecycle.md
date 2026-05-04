# Phase 2 — Service Lifecycle Interface (Start / Suspend / Stop)

> **Goal**: Every service that manages a background connection, polling loop, or
> long-running resource exposes the same three-verb contract so the admin can
> control all services uniformly from `Admin → Services`.
> No service starts on its own — an explicit admin action is always required.

---

## Problem statement

### Current gaps (from audit)

| Service | Has lifecycle control? | Problem |
|---------|----------------------|---------|
| `IStreamingHubService` | Partial — `ConnectAsync` / `DisconnectAsync` only | No `Suspend`, no `ServiceState` property for the UI to bind to |
| `PollingPageService` (Phase 1) | Will have Start/Stop | Needs `Suspend` (pause ticking without disconnecting) |
| `MessageTailingService` (Phase 1) | Will have Start/Stop | Same |
| `IDemoModeService` | `Enable` / `Disable` / `Reset` — custom verbs | Inconsistent with the rest |
| `IUIModeService` | None | OK — mode-switch is not a lifecycle operation; no change needed |
| `IHelpContentService` | None | Read-only lookup; no change needed |
| `IWizardNavigationService` | `Start` / `Complete` / `Cancel` per-wizard | Wizard-scoped, not system-scoped; no change needed |

---

## New contract

### 2.1 — `IControllableService`

**File location**: `Services/IControllableService.cs`

```csharp
namespace Beep.StreamingEvents.Web.Web.Services;

/// <summary>
/// Uniform lifecycle contract for any service that can be started, suspended,
/// and stopped by an admin action.  All state transitions are async to support
/// network I/O (e.g. closing a SignalR connection).
/// </summary>
public interface IControllableService
{
    /// <summary>Current runtime state of the service.</summary>
    ServiceState State { get; }

    /// <summary>Last error message; null when State != Error.</summary>
    string? ErrorMessage { get; }

    /// <summary>Fired whenever <see cref="State"/> or <see cref="ErrorMessage"/> changes.</summary>
    event EventHandler<ServiceState>? StateChanged;

    /// <summary>Transition: Stopped → Starting → Running.</summary>
    Task StartAsync(CancellationToken ct = default);

    /// <summary>
    /// Transition: Running → Suspended.
    /// Pauses work without releasing underlying connections.
    /// </summary>
    Task SuspendAsync(CancellationToken ct = default);

    /// <summary>
    /// Transition: Suspended → Running.
    /// Resumes from a suspended state.
    /// </summary>
    Task ResumeAsync(CancellationToken ct = default);

    /// <summary>Transition: any → Stopping → Stopped.</summary>
    Task StopAsync(CancellationToken ct = default);
}
```

### 2.2 — `ServiceState` enum

```csharp
public enum ServiceState
{
    Stopped,
    Starting,
    Running,
    Suspended,
    Stopping,
    Error
}
```

---

## Implementations

### 2.3 — `IStreamingHubService` extends `IControllableService`

**File changed**: `Services/SignalR/IStreamingHubService.cs`

```csharp
public interface IStreamingHubService : IControllableService, IAsyncDisposable
{
    HubConnectionState HubState { get; }          // raw SDK state (kept for diagnostics)

    // Subscription groups (unchanged)
    Task SubscribeMetricsAsync(CancellationToken ct = default);
    Task UnsubscribeMetricsAsync(CancellationToken ct = default);
    // ... rest of subscriptions unchanged
}
```

**`StreamingHubService` implementation mapping**:

| `IControllableService` method | Maps to |
|-------------------------------|---------|
| `StartAsync` | existing `ConnectAsync` + set `State = Running` |
| `SuspendAsync` | disconnect from all hub groups, keep connection alive, set `State = Suspended` |
| `ResumeAsync` | re-join previously active groups, set `State = Running` |
| `StopAsync` | existing `DisconnectAsync` + set `State = Stopped` |

> **Note**: `ConnectAsync` and `DisconnectAsync` are kept as internal implementation details.
> External callers use `StartAsync` / `StopAsync`.

---

### 2.4 — `PollingPageService` implements `IControllableService`

**Behaviour**:

| Method | Action |
|--------|--------|
| `StartAsync` | Start `System.Timers.Timer` |
| `SuspendAsync` | Stop timer tick without disposing CTS; set `State = Suspended` |
| `ResumeAsync` | Restart timer; set `State = Running` |
| `StopAsync` | Stop timer, cancel CTS, dispose; set `State = Stopped` |

---

### 2.5 — `MessageTailingService` implements `IControllableService`

| Method | Action |
|--------|--------|
| `StartAsync` | Create `CancellationTokenSource`, start `RunTailingLoopAsync` |
| `SuspendAsync` | Cancel internal CTS without disposing; set `State = Suspended` |
| `ResumeAsync` | Restart loop with new CTS |
| `StopAsync` | Cancel + dispose CTS |

---

### 2.6 — `IDemoModeService` aligns verbs

Replace `EnableDemoAsync` / `DisableDemoAsync` with `StartAsync` / `StopAsync`.
`ResetDemoAsync` becomes `ResumeAsync` (restart the same scenario from scratch).

---

### 2.7 — Update `ConnectivityEffects`

**File changed**: `Store/Connectivity/ConnectivityEffects.cs`

```csharp
// Before
[EffectMethod(typeof(StartHubAction))]
public async Task HandleStartHub(IDispatcher dispatcher)
{
    await hubService.ConnectAsync();
    await hubService.SubscribeMetricsAsync();
    // ...
}

// After
[EffectMethod(typeof(StartHubAction))]
public async Task HandleStartHub(IDispatcher dispatcher)
{
    dispatcher.Dispatch(new HubConnectingAction());
    try
    {
        await hubService.StartAsync();
        // Subscriptions are now managed by the service internally on start
        dispatcher.Dispatch(new HubConnectedAction());
    }
    catch (Exception ex)
    {
        dispatcher.Dispatch(new HubConnectionFailedAction(ex.Message));
    }
}
```

Similarly update `HandleStopHub` → `hubService.StopAsync()` and  
`HandleReconnectHub` → `hubService.StopAsync()` then `hubService.StartAsync()`.

Add new effects:
- `HandleSuspendHub` → `hubService.SuspendAsync()`
- `HandleResumeHub` → `hubService.ResumeAsync()`

---

### 2.8 — Update `ConnectivityActions`

```csharp
// New commands
public sealed record SuspendHubAction;
public sealed record ResumeHubAction;
public sealed record SuspendPollingAction;
public sealed record ResumePollingAction;
```

---

### 2.9 — Map `ServiceState` to `ConnectivityState`

`ConnectivityState` already has `HubStatus : HubServiceStatus`.  
Replace the custom `HubServiceStatus` enum with `ServiceState` from Phase 2:

```csharp
[FeatureState]
public sealed record ConnectivityState
{
    public ServiceState HubStatus    { get; init; } = ServiceState.Stopped;
    public ServiceState PollingStatus { get; init; } = ServiceState.Stopped;
    public string? HubErrorMessage   { get; init; }
    public bool IsBusy               { get; init; }
}
```

---

### 2.10 — `ServicesPage` update

**Components/Pages/Admin/ServicesPage.razor** — add Suspend/Resume buttons:

```razor
<!-- Hub control row -->
<MudButtonGroup>
    <MudButton OnClick="() => Dispatcher.Dispatch(new StartHubAction())"
               Disabled="@(ConnectivityState.Value.HubStatus is not ServiceState.Stopped)">
        Connect
    </MudButton>
    <MudButton OnClick="() => Dispatcher.Dispatch(new SuspendHubAction())"
               Disabled="@(ConnectivityState.Value.HubStatus is not ServiceState.Running)">
        Suspend
    </MudButton>
    <MudButton OnClick="() => Dispatcher.Dispatch(new ResumeHubAction())"
               Disabled="@(ConnectivityState.Value.HubStatus is not ServiceState.Suspended)">
        Resume
    </MudButton>
    <MudButton OnClick="() => Dispatcher.Dispatch(new StopHubAction())"
               Disabled="@(ConnectivityState.Value.HubStatus is ServiceState.Stopped)">
        Disconnect
    </MudButton>
</MudButtonGroup>
```

---

## Execution order

```
2.1 + 2.2      (define IControllableService + ServiceState — no breaking changes)
2.3            (IStreamingHubService extends IControllableService)
2.4            (PollingPageService — depends on Phase 1)
2.5            (MessageTailingService — depends on Phase 1)
2.6            (IDemoModeService — small rename)
2.7 + 2.8      (ConnectivityEffects + new actions)
2.9            (ConnectivityState — swap enum)
2.10           (ServicesPage UI)
Build check
```

---

## Definition of done for Phase 2

- `IControllableService` defined and all target services implement it.
- `ConnectivityEffects` calls `StartAsync / SuspendAsync / ResumeAsync / StopAsync`.
- `Admin → Services` page exposes Start / Suspend / Resume / Stop for hub and polling.
- `HubServiceStatus` enum removed; replaced by `ServiceState`.
- Build passes with zero errors.
- Manual test: start hub → suspend → resume → stop all work from the admin page.

---

## Files affected

| File | Action |
|------|--------|
| `Services/IControllableService.cs` | **NEW** |
| `Services/SignalR/IStreamingHubService.cs` | Extend `IControllableService`; keep subscriptions |
| `Services/SignalR/StreamingHubService.cs` | Implement `StartAsync / SuspendAsync / ResumeAsync / StopAsync` |
| `Services/UX/DemoModeService.cs` | Align verbs to `IControllableService` |
| `Services/PageServices/PollingPageService.cs` | Implement `IControllableService` (from Phase 1) |
| `Services/Messages/MessageTailingService.cs` | Implement `IControllableService` (from Phase 1) |
| `Store/Connectivity/ConnectivityActions.cs` | Add `SuspendHubAction`, `ResumeHubAction`, polling actions |
| `Store/Connectivity/ConnectivityEffects.cs` | Use `IControllableService` methods |
| `Store/Connectivity/ConnectivityReducers.cs` | Handle new actions |
| `Store/Connectivity/ConnectivityState.cs` | Replace `HubServiceStatus` with `ServiceState` |
| `Components/Pages/Admin/ServicesPage.razor` | Add Suspend / Resume buttons |
| `Components/Pages/Admin/ServicesPage.razor.cs` | Update computed properties for new `ServiceState` |
