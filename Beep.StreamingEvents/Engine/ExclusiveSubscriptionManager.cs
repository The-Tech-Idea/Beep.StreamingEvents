using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.Engine;

/// <summary>
/// Manages exclusive subscriptions: exactly one consumer per (topic, subscriptionName).
/// A second consumer attempt will be rejected until the first disconnects.
/// </summary>
public sealed class ExclusiveSubscriptionManager
{
    private readonly ConcurrentDictionary<string, ExclusiveLock> _locks = new();
    private readonly ILogger<ExclusiveSubscriptionManager> _logger;

    public ExclusiveSubscriptionManager(ILogger<ExclusiveSubscriptionManager> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Attempts to acquire an exclusive lock for a subscription.
    /// Returns true if the consumer acquired the lock, false if another consumer holds it.
    /// </summary>
    public bool TryAcquire(string topic, string subscriptionName, string consumerId)
    {
        var key = BuildKey(topic, subscriptionName);
        var newLock = new ExclusiveLock(consumerId, DateTime.UtcNow);

        if (_locks.TryAdd(key, newLock))
        {
            _logger.LogInformation("Exclusive lock acquired: {Topic}/{Subscription} by {Consumer}",
                topic, subscriptionName, consumerId);
            return true;
        }

        // Already held — check if same consumer (idempotent re-acquire)
        if (_locks.TryGetValue(key, out var existing) && existing.ConsumerId == consumerId)
            return true;

        _logger.LogWarning("Exclusive lock denied: {Topic}/{Subscription} held by {Holder}, requested by {Consumer}",
            topic, subscriptionName, existing?.ConsumerId ?? "unknown", consumerId);
        return false;
    }

    /// <summary>
    /// Releases the exclusive lock for a subscription (on consumer disconnect).
    /// </summary>
    public bool Release(string topic, string subscriptionName, string consumerId)
    {
        var key = BuildKey(topic, subscriptionName);

        if (_locks.TryGetValue(key, out var existing) && existing.ConsumerId == consumerId)
        {
            _locks.TryRemove(key, out _);
            _logger.LogInformation("Exclusive lock released: {Topic}/{Subscription} by {Consumer}",
                topic, subscriptionName, consumerId);
            return true;
        }

        return false;
    }

    /// <summary>Returns the consumer ID currently holding the lock, or null if unlocked.</summary>
    public string? GetHolder(string topic, string subscriptionName)
    {
        var key = BuildKey(topic, subscriptionName);
        return _locks.TryGetValue(key, out var l) ? l.ConsumerId : null;
    }

    /// <summary>Returns all active exclusive locks.</summary>
    public ConcurrentDictionary<string, ExclusiveLock> GetAllLocks() => _locks;

    private static string BuildKey(string topic, string subscriptionName)
        => $"{topic}::{subscriptionName}";

    public sealed record ExclusiveLock(string ConsumerId, DateTime AcquiredAt);
}
