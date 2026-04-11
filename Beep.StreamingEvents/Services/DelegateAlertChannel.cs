using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>Delegate-based notification channel for custom alert integrations.</summary>
public sealed class DelegateAlertChannel : IAlertNotificationChannel
{
    private readonly Func<AlertHistoryEntry, CancellationToken, Task> _handler;

    /// <inheritdoc />
    public string Name { get; }

    /// <param name="name">Display name for the channel.</param>
    /// <param name="handler">Async handler invoked when an alert fires.</param>
    public DelegateAlertChannel(string name, Func<AlertHistoryEntry, CancellationToken, Task> handler)
    {
        Name     = name    ?? throw new ArgumentNullException(nameof(name));
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    /// <inheritdoc />
    public async Task NotifyAsync(AlertHistoryEntry alert, CancellationToken ct = default) =>
        await _handler(alert, ct).ConfigureAwait(false);
}
