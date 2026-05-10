using Beep.StreamingEvents.Web.Contracts.Hubs;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Microsoft.AspNetCore.SignalR;

namespace Beep.StreamingEvents.Web.ApiService.Hubs.Broadcasters;

/// <summary>
/// Lifecycle service for the event tail streaming subsystem. Actual per-topic-partition
/// consumer loops are managed by <see cref="EventTailTracker"/>; this service periodically
/// logs active subscription counts for operational visibility.
/// </summary>
public sealed class EventTailBroadcaster : BackgroundService
{
    private static readonly TimeSpan _statusInterval = TimeSpan.FromSeconds(30);

    private readonly IEventTailTracker _tracker;
    private readonly ILogger<EventTailBroadcaster> _logger;

    public EventTailBroadcaster(
        IEventTailTracker tracker,
        ILogger<EventTailBroadcaster> logger)
    {
        _tracker = tracker;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("EventTailBroadcaster started — consumer loops managed by EventTailTracker.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(_statusInterval, stoppingToken).ConfigureAwait(false);

                var active = _tracker.ActiveSubscriptions;
                if (active.Count > 0)
                {
                    _logger.LogDebug("EventTail active subscriptions: {Count} — [{Subscriptions}]",
                        active.Count,
                        string.Join(", ", active.Select(s => $"{s.Topic}:{s.Partition}")));
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in EventTailBroadcaster status loop.");
            }
        }

        _logger.LogInformation("EventTailBroadcaster stopped.");
    }
}
