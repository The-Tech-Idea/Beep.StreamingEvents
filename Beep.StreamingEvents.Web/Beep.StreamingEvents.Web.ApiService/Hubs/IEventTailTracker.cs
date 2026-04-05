namespace Beep.StreamingEvents.Web.ApiService.Hubs;

/// <summary>
/// Tracks active event-tail SignalR subscriptions and manages per-topic-partition
/// consumer loops that push <see cref="Models.ViewModels.EventTailEntryViewModel"/>
/// messages to the correct hub group.
/// </summary>
public interface IEventTailTracker
{
    /// <summary>
    /// Increments the subscriber count for the given topic-partition. When the count
    /// transitions from 0 → 1, a background consumer loop is started automatically.
    /// </summary>
    void Subscribe(string topic, int partition);

    /// <summary>
    /// Decrements the subscriber count for the given topic-partition. When the count
    /// reaches 0, the background consumer loop for that pair is cancelled.
    /// </summary>
    void Unsubscribe(string topic, int partition);

    /// <summary>Returns the set of currently active (topic, partition) pairs.</summary>
    IReadOnlyCollection<(string Topic, int Partition)> ActiveSubscriptions { get; }
}
