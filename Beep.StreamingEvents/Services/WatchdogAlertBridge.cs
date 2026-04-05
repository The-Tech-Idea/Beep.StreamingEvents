using System;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Subscribes to <see cref="IStreamWatchdog"/> events and pushes them
/// into the <see cref="IAlertSink"/> (typically <see cref="AlertManager"/>).
/// </summary>
public sealed class WatchdogAlertBridge : IDisposable
{
    private readonly IStreamWatchdog _watchdog;
    private readonly IAlertSink _alertSink;

    public WatchdogAlertBridge(IStreamWatchdog watchdog, IAlertSink alertSink)
    {
        _watchdog = watchdog ?? throw new ArgumentNullException(nameof(watchdog));
        _alertSink = alertSink ?? throw new ArgumentNullException(nameof(alertSink));

        _watchdog.AlertRaised += OnAlertRaised;
        _watchdog.NodeHealthChanged += OnHealthChanged;
    }

    private async void OnAlertRaised(object sender, WatchdogAlertEventArgs e)
    {
        try
        {
            await _alertSink.RaiseAsync("Watchdog", e.Severity.ToString(), e.Message).ConfigureAwait(false);
        }
        catch { /* swallow to avoid killing event dispatch */ }
    }

    private async void OnHealthChanged(object sender, NodeHealthChangedEventArgs e)
    {
        try
        {
            var severity = e.WasPreviouslyHealthy ? "Warning" : "Info";
            var msg = $"Node {e.NodeId} health changed (wasHealthy={e.WasPreviouslyHealthy})";
            await _alertSink.RaiseAsync("Watchdog", severity, msg).ConfigureAwait(false);
        }
        catch { /* swallow to avoid killing event dispatch */ }
    }

    public void Dispose()
    {
        _watchdog.AlertRaised -= OnAlertRaised;
        _watchdog.NodeHealthChanged -= OnHealthChanged;
    }
}
