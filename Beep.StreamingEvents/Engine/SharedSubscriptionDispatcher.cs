using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.Engine;

/// <summary>
/// Dispatches messages round-robin to multiple consumers within a shared subscription.
/// No partition affinity — each message goes to the next available consumer.
/// </summary>
public sealed class SharedSubscriptionDispatcher
{
    private readonly ConcurrentDictionary<string, SharedGroup> _groups = new();
    private readonly ILogger<SharedSubscriptionDispatcher> _logger;

    public SharedSubscriptionDispatcher(ILogger<SharedSubscriptionDispatcher> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Registers a consumer in a shared subscription group.</summary>
    public void AddConsumer(string topic, string subscriptionName, string consumerId)
    {
        var key = BuildKey(topic, subscriptionName);
        var group = _groups.GetOrAdd(key, _ => new SharedGroup());

        if (group.Consumers.TryAdd(consumerId, DateTime.UtcNow))
        {
            _logger.LogInformation("Shared consumer added: {Consumer} to {Topic}/{Subscription} (total: {Count})",
                consumerId, topic, subscriptionName, group.Consumers.Count);
        }
    }

    /// <summary>Removes a consumer from a shared subscription group.</summary>
    public void RemoveConsumer(string topic, string subscriptionName, string consumerId)
    {
        var key = BuildKey(topic, subscriptionName);
        if (_groups.TryGetValue(key, out var group))
        {
            group.Consumers.TryRemove(consumerId, out _);
            _logger.LogInformation("Shared consumer removed: {Consumer} from {Topic}/{Subscription} (remaining: {Count})",
                consumerId, topic, subscriptionName, group.Consumers.Count);

            if (group.Consumers.IsEmpty)
                _groups.TryRemove(key, out _);
        }
    }

    /// <summary>
    /// Selects the next consumer for message dispatch using round-robin.
    /// Returns null if no consumers are registered.
    /// </summary>
    public string? SelectConsumer(string topic, string subscriptionName)
    {
        var key = BuildKey(topic, subscriptionName);
        if (!_groups.TryGetValue(key, out var group) || group.Consumers.IsEmpty)
            return null;

        var consumers = group.Consumers.Keys.ToArray();
        if (consumers.Length == 0) return null;

        var index = Interlocked.Increment(ref group.RoundRobinIndex);
        // Ensure non-negative after overflow
        var selected = consumers[((index % consumers.Length) + consumers.Length) % consumers.Length];
        return selected;
    }

    /// <summary>Returns all consumer IDs in a shared group.</summary>
    public IReadOnlyList<string> GetConsumers(string topic, string subscriptionName)
    {
        var key = BuildKey(topic, subscriptionName);
        if (_groups.TryGetValue(key, out var group))
            return group.Consumers.Keys.ToList();
        return Array.Empty<string>();
    }

    /// <summary>Returns all active shared groups.</summary>
    public IReadOnlyDictionary<string, int> GetAllGroups()
        => _groups.ToDictionary(kv => kv.Key, kv => kv.Value.Consumers.Count);

    /// <summary>Pre-creates an empty shared subscription group (appears in listings).</summary>
    public void EnsureGroup(string topic, string subscriptionName)
    {
        var key = BuildKey(topic, subscriptionName);
        _groups.GetOrAdd(key, _ => new SharedGroup());
    }

    private static string BuildKey(string topic, string subscriptionName)
        => $"{topic}::{subscriptionName}";

    private sealed class SharedGroup
    {
        public ConcurrentDictionary<string, DateTime> Consumers { get; } = new();
        public int RoundRobinIndex;
    }
}
