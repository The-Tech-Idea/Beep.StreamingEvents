using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Connectivity;

[FeatureState]
public sealed record ConnectivityState
{
    /// <summary>Admin-level hub lifecycle state.</summary>
    public ServiceState HubStatus { get; init; } = ServiceState.Stopped;

    /// <summary>Admin-level polling timer lifecycle state.</summary>
    public ServiceState PollingStatus { get; init; } = ServiceState.Stopped;

    /// <summary>Last error message when HubStatus == Error.</summary>
    public string? HubErrorMessage { get; init; }

    /// <summary>True while a Start/Stop/Reconnect effect is in-flight.</summary>
    public bool IsBusy { get; init; }

    /// <summary>Controls whether dashboard HTTP polling timers are active.</summary>
    public bool PollingEnabled { get; init; } = false;
}
