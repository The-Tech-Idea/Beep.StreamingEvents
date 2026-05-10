using System.Collections.Concurrent;
using Beep.StreamingEvents.Web.Contracts.Hubs;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Microsoft.AspNetCore.SignalR;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Web.ApiService.Hubs;

/// <summary>
/// Manages per-topic-partition consumer loops that push live events to SignalR groups.
/// When the first client subscribes to a (topic, partition), a background consumer is
/// started. When the last client unsubscribes, the consumer is cancelled.
/// Registered as singleton and injected into both <see cref="StreamingHub"/> and
/// <see cref="Broadcasters.EventTailBroadcaster"/>.
/// </summary>
public sealed class EventTailTracker : IEventTailTracker, IDisposable
{
    private readonly record struct TailKey(string Topic, int Partition);

    private sealed class SubscriptionState
    {
        public int SubscriberCount;
        public CancellationTokenSource? Cts;
    }

    private readonly ConcurrentDictionary<TailKey, SubscriptionState> _subscriptions = new();
    private readonly EventStreamingCoordinator _coordinator;
    private readonly IHubContext<StreamingHub, IStreamingHubClient> _hub;
    private readonly ILogger<EventTailTracker> _logger;

    public EventTailTracker(
        EventStreamingCoordinator coordinator,
        IHubContext<StreamingHub, IStreamingHubClient> hub,
        ILogger<EventTailTracker> logger)
    {
        _coordinator = coordinator;
        _hub = hub;
        _logger = logger;
    }

    public IReadOnlyCollection<(string Topic, int Partition)> ActiveSubscriptions =>
        _subscriptions
            .Where(kv => kv.Value.SubscriberCount > 0)
            .Select(kv => (kv.Key.Topic, kv.Key.Partition))
            .ToList()
            .AsReadOnly();

    public void Subscribe(string topic, int partition)
    {
        var key = new TailKey(topic, partition);
        var state = _subscriptions.GetOrAdd(key, _ => new SubscriptionState());

        var newCount = Interlocked.Increment(ref state.SubscriberCount);
        if (newCount == 1)
        {
            StartConsumerLoop(key, state);
        }

        _logger.LogDebug("EventTail subscribe: {Topic}:{Partition} → {Count} subscriber(s)",
            topic, partition, newCount);
    }

    public void Unsubscribe(string topic, int partition)
    {
        var key = new TailKey(topic, partition);
        if (!_subscriptions.TryGetValue(key, out var state))
            return;

        var newCount = Interlocked.Decrement(ref state.SubscriberCount);
        if (newCount <= 0)
        {
            Interlocked.Exchange(ref state.SubscriberCount, 0);
            StopConsumerLoop(state);
            _subscriptions.TryRemove(key, out _);
        }

        _logger.LogDebug("EventTail unsubscribe: {Topic}:{Partition} → {Count} subscriber(s)",
            topic, partition, Math.Max(0, newCount));
    }

    private void StartConsumerLoop(TailKey key, SubscriptionState state)
    {
        var cts = new CancellationTokenSource();
        state.Cts = cts;

        _ = Task.Run(async () =>
        {
            var groupName = HubGroupNames.EventTail(key.Topic, key.Partition);
            var sub = new SubscriptionDescriptor
            {
                TopicName = key.Topic,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId = $"signalr-tail-{key.Topic}-{key.Partition}",
                    MaxConcurrency = 1,
                    AutoCommit = true,
                },
            };

            _logger.LogInformation("Starting event tail consumer for {Topic}:{Partition}",
                key.Topic, key.Partition);

            try
            {
                await foreach (var received in _coordinator.StreamAsync<string>(sub, channelCapacity: 128, cts.Token).ConfigureAwait(false))
                {
                    var entry = new EventTailEntryViewModel
                    {
                        Topic = received.Partition?.Topic ?? key.Topic,
                        Partition = received.Partition?.PartitionId ?? key.Partition,
                        Offset = received.Partition?.Offset ?? 0,
                        Key = received.Envelope.PartitionKey,
                        Value = received.Envelope.Payload?.ToString(),
                        Headers = received.Envelope.Headers?.All
                                  ?? (IReadOnlyDictionary<string, string>)new Dictionary<string, string>(),
                        Timestamp = received.Envelope.OccurredAt != default
                            ? new DateTimeOffset(received.Envelope.OccurredAt, TimeSpan.Zero)
                            : DateTimeOffset.UtcNow,
                    };

                    await _hub.Clients.Group(groupName).EventReceivedAsync(entry, cts.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on unsubscribe.
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Event tail consumer error for {Topic}:{Partition}",
                    key.Topic, key.Partition);
            }

            _logger.LogInformation("Stopped event tail consumer for {Topic}:{Partition}",
                key.Topic, key.Partition);
        }, cts.Token);
    }

    private static void StopConsumerLoop(SubscriptionState state)
    {
        try { state.Cts?.Cancel(); }
        catch (ObjectDisposedException) { }
        finally
        {
            state.Cts?.Dispose();
            state.Cts = null;
        }
    }

    public void Dispose()
    {
        foreach (var kv in _subscriptions)
        {
            StopConsumerLoop(kv.Value);
        }
        _subscriptions.Clear();
    }
}
