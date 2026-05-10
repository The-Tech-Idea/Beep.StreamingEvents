namespace Beep.StreamingEvents.Web.Web.Services.Messages;

/// <summary>
/// Owns the <see cref="PeriodicTimer"/> and <see cref="CancellationTokenSource"/> for
/// message-browser tail-following.  Pages inject this instead of managing the loop directly.
/// </summary>
public interface IMessageTailingService : IControllableService, IDisposable
{
    /// <summary>
    /// Configure the tick callback and start the 2-second tailing loop.
    /// Stops any previous loop first.
    /// </summary>
    void Start(Func<Task> onTick);

    /// <summary>Stop the current tailing loop and release the CTS.</summary>
    void Stop();
}

public sealed class MessageTailingService : IMessageTailingService
{
    private CancellationTokenSource? _cts;
    private Func<Task>? _onTick;
    private bool _disposed;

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
        if (_onTick is not null)
            StartLoop();
        return Task.CompletedTask;
    }

    public Task SuspendAsync(CancellationToken ct = default)
    {
        if (State is not ServiceState.Running)
            return Task.CompletedTask;

        StopLoop();
        SetState(ServiceState.Suspended);
        return Task.CompletedTask;
    }

    public Task ResumeAsync(CancellationToken ct = default)
    {
        if (State is not ServiceState.Suspended || _onTick is null)
            return Task.CompletedTask;

        StartLoop();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        Stop();
        return Task.CompletedTask;
    }

    // ── IMessageTailingService ─────────────────────────────────────────────
    public bool IsTailing => State is ServiceState.Running;

    public void Start(Func<Task> onTick)
    {
        _onTick = onTick;
        StartLoop();
    }

    public void Stop()
    {
        StopLoop();
        SetState(ServiceState.Stopped);
    }

    private void StartLoop()
    {
        StopLoop();
        _cts = new CancellationTokenSource();
        _ = RunLoopAsync(_cts.Token);
        SetState(ServiceState.Running);
    }

    private void StopLoop()
    {
        if (_cts is null)
            return;

        _cts.Cancel();
        _cts.Dispose();
        _cts = null;
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));

        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                if (_onTick is not null)
                    await _onTick().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Stop();
    }
}
