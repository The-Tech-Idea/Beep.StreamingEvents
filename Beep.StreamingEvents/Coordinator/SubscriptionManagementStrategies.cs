using System;
using System.Collections.Generic;
using System.Linq;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Engine;

namespace TheTechIdea.Beep.StreamandEvents;

internal interface ISubscriptionManagementStrategy
{
    SubscriptionType Type { get; }

    IEnumerable<SubscriptionSummaryDto> ListSubscriptions(string? topicFilter);

    SubscriptionDetailDto? GetSubscriptionDetail(string topic, string subscriptionName);

    bool CreateSubscription(string topic, string subscriptionName, int keySharedBuckets);

    bool DeleteSubscription(string topic, string subscriptionName);

    bool DisconnectConsumer(string topic, string subscriptionName, string consumerId);
}

internal static class SubscriptionManagementKey
{
    public static (string Topic, string SubscriptionName) Split(string key)
    {
        var parts = key.Split("::", 2);
        return (parts[0], parts.Length > 1 ? parts[1] : string.Empty);
    }

    public static bool MatchesTopicFilter(string topic, string? topicFilter) =>
        topicFilter is null || topic.Contains(topicFilter, StringComparison.OrdinalIgnoreCase);
}

internal sealed class ExclusiveSubscriptionManagementStrategy : ISubscriptionManagementStrategy
{
    private readonly ExclusiveSubscriptionManager _manager;

    public ExclusiveSubscriptionManagementStrategy(ExclusiveSubscriptionManager manager)
    {
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));
    }

    public SubscriptionType Type => SubscriptionType.Exclusive;

    public IEnumerable<SubscriptionSummaryDto> ListSubscriptions(string? topicFilter)
    {
        foreach (var (key, _) in _manager.GetAllLocks())
        {
            var (topic, subscriptionName) = SubscriptionManagementKey.Split(key);
            if (!SubscriptionManagementKey.MatchesTopicFilter(topic, topicFilter))
                continue;

            yield return new SubscriptionSummaryDto
            {
                Topic = topic,
                SubscriptionName = subscriptionName,
                Type = nameof(SubscriptionType.Exclusive),
                ConsumerCount = 1,
                State = "Active"
            };
        }
    }

    public SubscriptionDetailDto? GetSubscriptionDetail(string topic, string subscriptionName)
    {
        var holder = _manager.GetHolder(topic, subscriptionName);
        return holder is null
            ? null
            : new SubscriptionDetailDto
            {
                Topic = topic,
                SubscriptionName = subscriptionName,
                Type = nameof(SubscriptionType.Exclusive),
                ConsumerCount = 1,
                State = "Active",
                ActiveConsumer = holder
            };
    }

    public bool CreateSubscription(string topic, string subscriptionName, int keySharedBuckets) => true;

    public bool DeleteSubscription(string topic, string subscriptionName)
    {
        var holder = _manager.GetHolder(topic, subscriptionName);
        return holder is not null && _manager.Release(topic, subscriptionName, holder);
    }

    public bool DisconnectConsumer(string topic, string subscriptionName, string consumerId) =>
        _manager.Release(topic, subscriptionName, consumerId);
}

internal sealed class SharedSubscriptionManagementStrategy : ISubscriptionManagementStrategy
{
    private readonly SharedSubscriptionDispatcher _dispatcher;

    public SharedSubscriptionManagementStrategy(SharedSubscriptionDispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public SubscriptionType Type => SubscriptionType.Shared;

    public IEnumerable<SubscriptionSummaryDto> ListSubscriptions(string? topicFilter)
    {
        foreach (var (key, count) in _dispatcher.GetAllGroups())
        {
            var (topic, subscriptionName) = SubscriptionManagementKey.Split(key);
            if (!SubscriptionManagementKey.MatchesTopicFilter(topic, topicFilter))
                continue;

            yield return new SubscriptionSummaryDto
            {
                Topic = topic,
                SubscriptionName = subscriptionName,
                Type = nameof(SubscriptionType.Shared),
                ConsumerCount = count,
                State = count > 0 ? "Active" : "Idle"
            };
        }
    }

    public SubscriptionDetailDto? GetSubscriptionDetail(string topic, string subscriptionName)
    {
        var consumers = _dispatcher.GetConsumers(topic, subscriptionName);
        return consumers.Count == 0
            ? null
            : new SubscriptionDetailDto
            {
                Topic = topic,
                SubscriptionName = subscriptionName,
                Type = nameof(SubscriptionType.Shared),
                ConsumerCount = consumers.Count,
                State = "Active"
            };
    }

    public bool CreateSubscription(string topic, string subscriptionName, int keySharedBuckets)
    {
        _dispatcher.EnsureGroup(topic, subscriptionName);
        return true;
    }

    public bool DeleteSubscription(string topic, string subscriptionName)
    {
        var consumers = _dispatcher.GetConsumers(topic, subscriptionName);
        if (consumers.Count == 0)
            return false;

        foreach (var consumer in consumers)
            _dispatcher.RemoveConsumer(topic, subscriptionName, consumer);

        return true;
    }

    public bool DisconnectConsumer(string topic, string subscriptionName, string consumerId)
    {
        var consumers = _dispatcher.GetConsumers(topic, subscriptionName);
        if (!consumers.Contains(consumerId, StringComparer.Ordinal))
            return false;

        _dispatcher.RemoveConsumer(topic, subscriptionName, consumerId);
        return true;
    }
}

internal sealed class FailoverSubscriptionManagementStrategy : ISubscriptionManagementStrategy
{
    private static readonly TimeSpan DefaultFailoverTimeout = TimeSpan.FromSeconds(30);
    private readonly FailoverSubscriptionManager _manager;

    public FailoverSubscriptionManagementStrategy(FailoverSubscriptionManager manager)
    {
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));
    }

    public SubscriptionType Type => SubscriptionType.Failover;

    public IEnumerable<SubscriptionSummaryDto> ListSubscriptions(string? topicFilter)
    {
        foreach (var (key, count) in _manager.GetAllGroups())
        {
            var (topic, subscriptionName) = SubscriptionManagementKey.Split(key);
            if (!SubscriptionManagementKey.MatchesTopicFilter(topic, topicFilter))
                continue;

            yield return new SubscriptionSummaryDto
            {
                Topic = topic,
                SubscriptionName = subscriptionName,
                Type = nameof(SubscriptionType.Failover),
                ConsumerCount = count,
                State = count > 0 ? "Active" : "Idle"
            };
        }
    }

    public SubscriptionDetailDto? GetSubscriptionDetail(string topic, string subscriptionName)
    {
        var active = _manager.GetActiveConsumer(topic, subscriptionName);
        var standbys = _manager.GetStandbys(topic, subscriptionName);
        return active is null && standbys.Count == 0
            ? null
            : new SubscriptionDetailDto
            {
                Topic = topic,
                SubscriptionName = subscriptionName,
                Type = nameof(SubscriptionType.Failover),
                ConsumerCount = (active is not null ? 1 : 0) + standbys.Count,
                State = active is not null ? "Active" : "Failover",
                ActiveConsumer = active,
                Standbys = standbys
            };
    }

    public bool CreateSubscription(string topic, string subscriptionName, int keySharedBuckets)
    {
        _manager.EnsureGroup(topic, subscriptionName, DefaultFailoverTimeout);
        return true;
    }

    public bool DeleteSubscription(string topic, string subscriptionName)
    {
        var active = _manager.GetActiveConsumer(topic, subscriptionName);
        var standbys = _manager.GetStandbys(topic, subscriptionName);
        if (active is null && standbys.Count == 0)
            return false;

        if (active is not null)
            _manager.RemoveConsumer(topic, subscriptionName, active);

        foreach (var standby in standbys)
            _manager.RemoveConsumer(topic, subscriptionName, standby);

        return true;
    }

    public bool DisconnectConsumer(string topic, string subscriptionName, string consumerId)
    {
        var active = _manager.GetActiveConsumer(topic, subscriptionName);
        var standbys = _manager.GetStandbys(topic, subscriptionName);
        if (!string.Equals(active, consumerId, StringComparison.Ordinal)
            && !standbys.Contains(consumerId, StringComparer.Ordinal))
            return false;

        _manager.RemoveConsumer(topic, subscriptionName, consumerId);
        return true;
    }
}

internal sealed class KeySharedSubscriptionManagementStrategy : ISubscriptionManagementStrategy
{
    private readonly KeySharedRouter _router;

    public KeySharedSubscriptionManagementStrategy(KeySharedRouter router)
    {
        _router = router ?? throw new ArgumentNullException(nameof(router));
    }

    public SubscriptionType Type => SubscriptionType.KeyShared;

    public IEnumerable<SubscriptionSummaryDto> ListSubscriptions(string? topicFilter)
    {
        foreach (var (key, count) in _router.GetAllGroups())
        {
            var (topic, subscriptionName) = SubscriptionManagementKey.Split(key);
            if (!SubscriptionManagementKey.MatchesTopicFilter(topic, topicFilter))
                continue;

            yield return new SubscriptionSummaryDto
            {
                Topic = topic,
                SubscriptionName = subscriptionName,
                Type = nameof(SubscriptionType.KeyShared),
                ConsumerCount = count,
                State = count > 0 ? "Active" : "Idle"
            };
        }
    }

    public SubscriptionDetailDto? GetSubscriptionDetail(string topic, string subscriptionName)
    {
        var bucketMap = _router.GetConsumerBuckets(topic, subscriptionName);
        return bucketMap.Count == 0
            ? null
            : new SubscriptionDetailDto
            {
                Topic = topic,
                SubscriptionName = subscriptionName,
                Type = nameof(SubscriptionType.KeyShared),
                ConsumerCount = bucketMap.Count,
                State = "Active",
                BucketAssignments = bucketMap.ToDictionary(kv => kv.Key, kv => kv.Value.Count)
            };
    }

    public bool CreateSubscription(string topic, string subscriptionName, int keySharedBuckets)
    {
        _router.EnsureGroup(topic, subscriptionName, keySharedBuckets);
        return true;
    }

    public bool DeleteSubscription(string topic, string subscriptionName)
    {
        var bucketMap = _router.GetConsumerBuckets(topic, subscriptionName);
        if (bucketMap.Count == 0)
            return false;

        foreach (var consumer in bucketMap.Keys)
            _router.RemoveConsumer(topic, subscriptionName, consumer);

        return true;
    }

    public bool DisconnectConsumer(string topic, string subscriptionName, string consumerId)
    {
        var bucketMap = _router.GetConsumerBuckets(topic, subscriptionName);
        if (!bucketMap.ContainsKey(consumerId))
            return false;

        _router.RemoveConsumer(topic, subscriptionName, consumerId);
        return true;
    }
}