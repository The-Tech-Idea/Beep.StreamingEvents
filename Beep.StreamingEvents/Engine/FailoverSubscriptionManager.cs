using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.Engine;

/// <summary>
/// Manages failover subscriptions: one active consumer with ordered standbys.
/// On active failure (heartbeat timeout), the next standby is promoted.
/// </summary>
public sealed class FailoverSubscriptionManager : IDisposable
{
    private readonly ConcurrentDictionary<string, FailoverGroup> _groups = new();
    private readonly ILogger<FailoverSubscriptionManager> _logger;
    private readonly Timer _heartbeatChecker;
    private bool _disposed;

    public FailoverSubscriptionManager(ILogger<FailoverSubscriptionManager> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        // Check heartbeats every 5 seconds
        _heartbeatChecker = new Timer(CheckHeartbeats, null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// Registers a consumer. The first consumer becomes active; subsequent ones are standbys.
    /// </summary>
    public FailoverRole AddConsumer(string topic, string subscriptionName, string consumerId, TimeSpan failoverTimeout)
    {
        var key = BuildKey(topic, subscriptionName);
        var group = _groups.GetOrAdd(key, _ => new FailoverGroup(failoverTimeout));

        lock (group.Lock)
        {
            var member = new FailoverMember(consumerId, DateTime.UtcNow);

            if (group.Active == null)
            {
                group.Active = member;
                _logger.LogInformation("Failover active: {Consumer} for {Topic}/{Subscription}",
                    consumerId, topic, subscriptionName);
                return FailoverRole.Active;
            }

            // Already active? Refresh heartbeat
            if (group.Active.ConsumerId == consumerId)
            {
                group.Active = group.Active with { LastHeartbeat = DateTime.UtcNow };
                return FailoverRole.Active;
            }

            // Add as standby if not already present
            if (!group.Standbys.Any(s => s.ConsumerId == consumerId))
            {
                group.Standbys.Add(member);
                _logger.LogInformation("Failover standby: {Consumer} for {Topic}/{Subscription} (position: {Pos})",
                    consumerId, topic, subscriptionName, group.Standbys.Count);
            }

            return FailoverRole.Standby;
        }
    }

    /// <summary>Updates the heartbeat timestamp for a consumer.</summary>
    public void Heartbeat(string topic, string subscriptionName, string consumerId)
    {
        var key = BuildKey(topic, subscriptionName);
        if (!_groups.TryGetValue(key, out var group)) return;

        lock (group.Lock)
        {
            if (group.Active?.ConsumerId == consumerId)
            {
                group.Active = group.Active with { LastHeartbeat = DateTime.UtcNow };
                return;
            }

            var idx = group.Standbys.FindIndex(s => s.ConsumerId == consumerId);
            if (idx >= 0)
                group.Standbys[idx] = group.Standbys[idx] with { LastHeartbeat = DateTime.UtcNow };
        }
    }

    /// <summary>Removes a consumer from the failover group.</summary>
    public void RemoveConsumer(string topic, string subscriptionName, string consumerId)
    {
        var key = BuildKey(topic, subscriptionName);
        if (!_groups.TryGetValue(key, out var group)) return;

        lock (group.Lock)
        {
            if (group.Active?.ConsumerId == consumerId)
            {
                group.Active = null;
                PromoteNextStandby(key, group, topic, subscriptionName);
                return;
            }

            group.Standbys.RemoveAll(s => s.ConsumerId == consumerId);
        }
    }

    /// <summary>Returns the currently active consumer for a subscription, or null.</summary>
    public string? GetActiveConsumer(string topic, string subscriptionName)
    {
        var key = BuildKey(topic, subscriptionName);
        return _groups.TryGetValue(key, out var group) ? group.Active?.ConsumerId : null;
    }

    /// <summary>Returns the ordered list of standby consumers.</summary>
    public IReadOnlyList<string> GetStandbys(string topic, string subscriptionName)
    {
        var key = BuildKey(topic, subscriptionName);
        if (_groups.TryGetValue(key, out var group))
        {
            lock (group.Lock)
                return group.Standbys.Select(s => s.ConsumerId).ToList();
        }
        return Array.Empty<string>();
    }

    /// <summary>Returns all failover groups as key → consumer count (active + standbys).</summary>
    public IReadOnlyDictionary<string, int> GetAllGroups()
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, group) in _groups)
        {
            lock (group.Lock)
                result[key] = (group.Active != null ? 1 : 0) + group.Standbys.Count;
        }
        return result;
    }

    /// <summary>Pre-creates an empty failover subscription group (appears in listings).</summary>
    public void EnsureGroup(string topic, string subscriptionName, TimeSpan failoverTimeout)
    {
        var key = BuildKey(topic, subscriptionName);
        _groups.GetOrAdd(key, _ => new FailoverGroup(failoverTimeout));
    }

    /// <summary>Event raised when failover occurs.</summary>
    public event Action<string, string, string, string>? FailoverOccurred; // topic, subscription, oldConsumer, newConsumer

    private void CheckHeartbeats(object? state)
    {
        foreach (var (key, group) in _groups)
        {
            lock (group.Lock)
            {
                if (group.Active == null) continue;

                var elapsed = DateTime.UtcNow - group.Active.LastHeartbeat;
                if (elapsed > group.FailoverTimeout)
                {
                    var parts = key.Split("::", 2);
                    var topic = parts[0];
                    var sub = parts.Length > 1 ? parts[1] : "";

                    var oldConsumer = group.Active.ConsumerId;
                    _logger.LogWarning("Failover triggered: {Consumer} timed out for {Topic}/{Subscription} (elapsed: {Elapsed})",
                        oldConsumer, topic, sub, elapsed);

                    group.Active = null;
                    PromoteNextStandby(key, group, topic, sub);
                }
            }
        }
    }

    private void PromoteNextStandby(string key, FailoverGroup group, string topic, string subscriptionName)
    {
        // Caller must hold group.Lock
        if (group.Standbys.Count > 0)
        {
            var promoted = group.Standbys[0];
            group.Standbys.RemoveAt(0);
            group.Active = promoted with { LastHeartbeat = DateTime.UtcNow };

            _logger.LogInformation("Failover promoted: {Consumer} for {Topic}/{Subscription}",
                promoted.ConsumerId, topic, subscriptionName);

            FailoverOccurred?.Invoke(topic, subscriptionName,
                "previous", promoted.ConsumerId);
        }
        else if (group.Active == null)
        {
            _groups.TryRemove(key, out _);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _heartbeatChecker.Dispose();
    }

    private static string BuildKey(string topic, string subscriptionName)
        => $"{topic}::{subscriptionName}";

    private sealed record FailoverMember(string ConsumerId, DateTime LastHeartbeat);

    private sealed class FailoverGroup
    {
        public FailoverGroup(TimeSpan failoverTimeout) => FailoverTimeout = failoverTimeout;
        public FailoverMember? Active;
        public List<FailoverMember> Standbys { get; } = new();
        public TimeSpan FailoverTimeout { get; }
        public object Lock { get; } = new();
    }

    public enum FailoverRole { Active, Standby }
}
