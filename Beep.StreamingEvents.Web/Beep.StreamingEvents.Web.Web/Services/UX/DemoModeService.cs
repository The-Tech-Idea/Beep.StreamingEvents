namespace Beep.StreamingEvents.Web.Web.Services.UX;

public interface IDemoModeService : IControllableService
{
    bool IsDemoMode { get; }
    string? ActiveScenario { get; }

    // Shims: domain-friendly names that map to IControllableService verbs.
    Task EnableDemoAsync(string scenario = "default", CancellationToken ct = default);
    Task DisableDemoAsync(CancellationToken ct = default);
    Task ResetDemoAsync(CancellationToken ct = default);
}

public sealed class DemoModeService : IDemoModeService
{
    private bool _isDemoMode;
    private string? _activeScenario;

    // ── IControllableService ───────────────────────────────────────────────
    public ServiceState State { get; private set; } = ServiceState.Stopped;
    public string? ErrorMessage => null;
    public event EventHandler<ServiceState>? StateChanged;

    private void SetState(ServiceState next)
    {
        State = next;
        StateChanged?.Invoke(this, next);
    }

    public Task StartAsync(CancellationToken ct = default) => EnableDemoAsync(ct: ct);
    public Task SuspendAsync(CancellationToken ct = default) => Task.CompletedTask;   // no-op for demo mode
    public Task ResumeAsync(CancellationToken ct = default) => ResetDemoAsync(ct);
    public Task StopAsync(CancellationToken ct = default) => DisableDemoAsync(ct);

    // ── IDemoModeService ───────────────────────────────────────────────────
    public bool IsDemoMode => _isDemoMode;
    public string? ActiveScenario => _activeScenario;

    public Task EnableDemoAsync(string scenario = "default", CancellationToken ct = default)
    {
        _isDemoMode = true;
        _activeScenario = scenario;
        SetState(ServiceState.Running);
        return Task.CompletedTask;
    }

    public Task DisableDemoAsync(CancellationToken ct = default)
    {
        _isDemoMode = false;
        _activeScenario = null;
        SetState(ServiceState.Stopped);
        return Task.CompletedTask;
    }

    public Task ResetDemoAsync(CancellationToken ct = default)
    {
        _activeScenario = "default";
        return Task.CompletedTask;
    }
}
