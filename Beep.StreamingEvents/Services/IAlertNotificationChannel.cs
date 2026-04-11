using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>Pluggable notification channel for alert dispatch.</summary>
public interface IAlertNotificationChannel
{
    /// <summary>Display name for the channel.</summary>
    string Name { get; }

    /// <summary>Sends the given fired-alert entry to this channel.</summary>
    Task NotifyAsync(AlertHistoryEntry alert, CancellationToken ct = default);
}
