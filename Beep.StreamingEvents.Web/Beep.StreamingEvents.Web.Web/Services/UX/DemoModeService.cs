using System.Text.Json;
using Microsoft.JSInterop;

namespace Beep.StreamingEvents.Web.Web.Services.UX;

public interface IDemoModeService : IControllableService
{
    bool IsDemoMode { get; }
    string? ActiveScenario { get; }
    Task LoadStateAsync(CancellationToken ct = default);

    // Shims: domain-friendly names that map to IControllableService verbs.
    Task EnableDemoAsync(string scenario = "default", CancellationToken ct = default);
    Task DisableDemoAsync(CancellationToken ct = default);
    Task ResetDemoAsync(CancellationToken ct = default);
}

public sealed class DemoModeService : IDemoModeService
{
    private const string StorageKey = "beep-demo-mode";

    private readonly IJSRuntime _js;
    private bool _isDemoMode;
    private string? _activeScenario;
    private bool _stateLoaded;

    public DemoModeService(IJSRuntime js) => _js = js;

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

    public async Task LoadStateAsync(CancellationToken ct = default)
    {
        if (_stateLoaded)
        {
            return;
        }

        try
        {
            var stored = await _js.InvokeAsync<string?>("localStorage.getItem", StorageKey).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(stored))
            {
                var snapshot = JsonSerializer.Deserialize<DemoModeSnapshot>(stored);
                ApplyState(snapshot?.IsDemoMode ?? false, snapshot?.ActiveScenario, raiseEvent: false);
            }
            else
            {
                ApplyState(false, null, raiseEvent: false);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSDisconnectedException or JSException)
        {
            ApplyState(false, null, raiseEvent: false);
        }
        finally
        {
            _stateLoaded = true;
        }
    }

    public Task EnableDemoAsync(string scenario = "default", CancellationToken ct = default)
    {
        ApplyState(true, scenario, raiseEvent: true);
        return PersistAsync();
    }

    public Task DisableDemoAsync(CancellationToken ct = default)
    {
        ApplyState(false, null, raiseEvent: true);
        return PersistAsync();
    }

    public Task ResetDemoAsync(CancellationToken ct = default)
    {
        ApplyState(_isDemoMode, "default", raiseEvent: _isDemoMode);
        return PersistAsync();
    }

    private void ApplyState(bool isDemoMode, string? activeScenario, bool raiseEvent)
    {
        _isDemoMode = isDemoMode;
        _activeScenario = isDemoMode ? activeScenario ?? "default" : null;

        var nextState = isDemoMode ? ServiceState.Running : ServiceState.Stopped;
        if (State != nextState)
        {
            if (raiseEvent)
            {
                SetState(nextState);
            }
            else
            {
                State = nextState;
            }
        }
    }

    private async Task PersistAsync()
    {
        _stateLoaded = true;

        try
        {
            var payload = JsonSerializer.Serialize(new DemoModeSnapshot
            {
                IsDemoMode = _isDemoMode,
                ActiveScenario = _activeScenario,
            });

            await _js.InvokeVoidAsync("localStorage.setItem", StorageKey, payload).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSDisconnectedException or JSException)
        {
        }
    }
}

internal sealed record DemoModeSnapshot
{
    public bool IsDemoMode { get; init; }
    public string? ActiveScenario { get; init; }
}
