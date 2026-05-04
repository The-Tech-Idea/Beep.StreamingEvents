namespace Beep.StreamingEvents.Web.Web.Services;

/// <summary>
/// Runtime state for any controllable background service.
/// </summary>
public enum ServiceState
{
    /// <summary>Service has not been started, or has been fully stopped.</summary>
    Stopped,
    /// <summary>Service is in the process of starting (e.g. opening a connection).</summary>
    Starting,
    /// <summary>Service is running normally.</summary>
    Running,
    /// <summary>Service is paused; underlying resources are still held.</summary>
    Suspended,
    /// <summary>Service is in the process of stopping.</summary>
    Stopping,
    /// <summary>Service encountered an unrecoverable error and is not running.</summary>
    Error
}

/// <summary>
/// Uniform lifecycle contract for any service that can be started, suspended,
/// and stopped by an admin action.  All state transitions are async to support
/// network I/O (e.g. closing a SignalR connection).
/// </summary>
public interface IControllableService
{
    /// <summary>Current runtime state of the service.</summary>
    ServiceState State { get; }

    /// <summary>Last error message; <see langword="null"/> when <see cref="State"/> != <see cref="ServiceState.Error"/>.</summary>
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
