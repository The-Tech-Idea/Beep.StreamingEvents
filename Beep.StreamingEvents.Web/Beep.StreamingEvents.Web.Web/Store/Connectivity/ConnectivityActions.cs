namespace Beep.StreamingEvents.Web.Web.Store.Connectivity;

// ── Commands (dispatched by UI / layout) ─────────────────────────────────────

/// <summary>Open the hub and subscribe to all always-on push groups.</summary>
public sealed record StartHubAction;

/// <summary>Gracefully disconnect from the hub.</summary>
public sealed record StopHubAction;

/// <summary>Disconnect then immediately reconnect (re-subscribes to groups).</summary>
public sealed record ReconnectHubAction;

/// <summary>Pause hub group subscriptions without closing the connection.</summary>
public sealed record SuspendHubAction;

/// <summary>Rejoin hub groups after a suspend.</summary>
public sealed record ResumeHubAction;

/// <summary>Enable or disable dashboard HTTP polling timers.</summary>
public sealed record SetPollingEnabledAction(bool Enabled);

/// <summary>Pause the polling timer without stopping it entirely.</summary>
public sealed record SuspendPollingAction;

/// <summary>Resume the polling timer after a suspend.</summary>
public sealed record ResumePollingAction;

// ── State notifications (dispatched by effects) ──────────────────────────────

public sealed record HubConnectingAction;
public sealed record HubConnectedAction;
public sealed record HubSuspendedAction;
public sealed record HubDisconnectedAction;
public sealed record HubConnectionFailedAction(string Message);
