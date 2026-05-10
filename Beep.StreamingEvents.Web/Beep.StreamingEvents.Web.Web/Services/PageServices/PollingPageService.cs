using Beep.StreamingEvents.Web.Web.Constants;

namespace Beep.StreamingEvents.Web.Web.Services.PageServices;

/// <summary>
/// Owns the <see cref="System.Timers.Timer"/> and background UI-clock loop shared between
/// dashboard pages. One instance per Blazor circuit; call <see cref="Start"/> on each page
/// visit and <see cref="StopAsync"/> on dispose.
/// </summary>
public interface IPollingPageService : IControllableService, IAsyncDisposable
{
    /// <summary>Seconds elapsed since the last call to <see cref="MarkRefreshed"/>.</summary>
    int SecondsSinceRefresh { get; }

    /// <summary>Timestamp of the last call to <see cref="MarkRefreshed"/>.</summary>
    DateTime LastRefresh { get; }

    /// <summary>
    /// Configure callbacks and start the data-refresh timer and the 1-second UI clock.
    /// Any previously running timers for this instance are stopped first.
    /// </summary>
    /// <param name="pollingEnabledCheck">Gate — data ticks are skipped when this returns false.</param>
    /// <param name="onDataTick">Async callback invoked by the data-refresh timer when polling is enabled.</param>
    /// <param name="onUiTick">Async callback invoked every ~1 second (used by pages to update freshness display).</param>
    /// <param name="dataInterval">Interval between data ticks; defaults to <see cref="UiConstants.ChartRefreshMs"/>.</param>
    void Start(
        Func<bool> pollingEnabledCheck,
        Func<Task> onDataTick,
        Func<Task> onUiTick,
        TimeSpan? dataInterval = null);

    /// <summary>Reset <see cref="SecondsSinceRefresh"/> to 0 (call whenever a data refresh is triggered).</summary>
    void MarkRefreshed();
}

public sealed class PollingPageService : IPollingPageService
{
    private System.Timers.Timer? _dataTimer;
    private CancellationTokenSource? _cts = new();
    private bool _disposed;
    private DateTime _lastRefresh = DateTime.Now;
    private int _secondsAgo;

    private Func<bool>? _pollingEnabledCheck;
    private Func<Task>? _onDataTick;
    private Func<Task>? _onUiTick;
    private TimeSpan _dataInterval = TimeSpan.FromMilliseconds(UiConstants.ChartRefreshMs);

    // ── IControllableService ───────────────────────────────────────────────
    public ServiceState State { get; private set; } = ServiceState.Stopped;
    public string? ErrorMessage { get; private set; }
    public event EventHandler<ServiceState>? StateChanged;

    private void SetState(ServiceState next, string? error = null)
    {
        State = next;
        ErrorMessage = error;
        StateChanged?.Invoke(this, next);
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        if (_pollingEnabledCheck is not null)
            StartTimers();
        return Task.CompletedTask;
    }

    public Task SuspendAsync(CancellationToken ct = default)
    {
        if (State is not ServiceState.Running)
            return Task.CompletedTask;

        _dataTimer?.Stop();
        SetState(ServiceState.Suspended);
        return Task.CompletedTask;
    }

    public Task ResumeAsync(CancellationToken ct = default)
    {
        if (State is not ServiceState.Suspended)
            return Task.CompletedTask;

        _dataTimer?.Start();
        SetState(ServiceState.Running);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        StopCore();
        return Task.CompletedTask;
    }

    // ── IPollingPageService ────────────────────────────────────────────────
    public int SecondsSinceRefresh => _secondsAgo;
    public DateTime LastRefresh => _lastRefresh;

    public void Start(
        Func<bool> pollingEnabledCheck,
        Func<Task> onDataTick,
        Func<Task> onUiTick,
        TimeSpan? dataInterval = null)
    {
        StopCore();

        _pollingEnabledCheck = pollingEnabledCheck;
        _onDataTick = onDataTick;
        _onUiTick = onUiTick;
        _dataInterval = dataInterval ?? TimeSpan.FromMilliseconds(UiConstants.ChartRefreshMs);
        _lastRefresh = DateTime.Now;
        _secondsAgo = 0;

        StartTimers();
    }

    private void StartTimers()
    {
        _cts = new CancellationTokenSource();

        _dataTimer = new System.Timers.Timer(_dataInterval.TotalMilliseconds);
        _dataTimer.Elapsed += (_, _) =>
        {
            if (_disposed) return;
            if (_pollingEnabledCheck?.Invoke() != true) return;
            _ = _onDataTick?.Invoke();
        };
        _dataTimer.AutoReset = true;
        _dataTimer.Start();

        _ = RunUiClockAsync(_cts.Token);
        SetState(ServiceState.Running);
    }

    public void MarkRefreshed()
    {
        _lastRefresh = DateTime.Now;
        _secondsAgo = 0;
    }

    private void StopCore()
    {
        _dataTimer?.Stop();
        _dataTimer?.Dispose();
        _dataTimer = null;

        var cts = _cts;
        _cts = null;

        if (cts is not null)
        {
            try
            {
                if (!cts.IsCancellationRequested)
                {
                    cts.Cancel();
                }
            }
            catch (ObjectDisposedException)
            {
            }

            cts.Dispose();
        }

        SetState(ServiceState.Stopped);
    }

    private async Task RunUiClockAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(1000, ct).ConfigureAwait(false);
                _secondsAgo = (int)(DateTime.Now - _lastRefresh).TotalSeconds;
                if (_onUiTick is not null)
                    await _onUiTick().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed) return ValueTask.CompletedTask;
        _disposed = true;
        StopCore();
        return ValueTask.CompletedTask;
    }
}
