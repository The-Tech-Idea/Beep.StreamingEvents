using System;
using System.Collections.Generic;
using System.Linq;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents;

internal sealed class SubscriptionManagerFacade : ISubscriptionAdminService
{
    private readonly IReadOnlyList<ISubscriptionManagementStrategy> _strategies;
    private readonly IReadOnlyDictionary<SubscriptionType, ISubscriptionManagementStrategy> _strategiesByType;
    private readonly StreamRuntimeSubscriptionCoordinator _runtimeSubscriptionCoordinator;

    public SubscriptionManagerFacade(
        IEnumerable<ISubscriptionManagementStrategy> strategies,
        StreamRuntimeSubscriptionCoordinator runtimeSubscriptionCoordinator = null)
    {
        ArgumentNullException.ThrowIfNull(strategies);

        var strategyList = strategies.Where(strategy => strategy is not null).ToList();
        if (strategyList.Count == 0)
            throw new ArgumentException("At least one subscription-management strategy is required.", nameof(strategies));

        _strategies = strategyList;
        _strategiesByType = strategyList.ToDictionary(strategy => strategy.Type);
        _runtimeSubscriptionCoordinator = runtimeSubscriptionCoordinator;
    }

    public IReadOnlyList<SubscriptionSummaryDto> ListSubscriptions(string? topicFilter)
        => _strategies.SelectMany(strategy => strategy.ListSubscriptions(topicFilter)).ToList();

    public SubscriptionDetailDto? GetSubscriptionDetail(string topic, string subscriptionName)
    {
        foreach (var strategy in _strategies)
        {
            var detail = strategy.GetSubscriptionDetail(topic, subscriptionName);
            if (detail is not null)
                return detail;
        }

        return null;
    }

    public bool CreateSubscription(string topic, string subscriptionName, SubscriptionType type, int keySharedBuckets = 256)
        => _strategiesByType.TryGetValue(type, out var strategy)
            && strategy.CreateSubscription(topic, subscriptionName, keySharedBuckets);

    public bool DeleteSubscription(string topic, string subscriptionName)
    {
        foreach (var strategy in _strategies)
        {
            if (strategy.DeleteSubscription(topic, subscriptionName))
                return true;
        }

        return false;
    }

    public bool DisconnectConsumer(string topic, string subscriptionName, string consumerId)
    {
        if (_runtimeSubscriptionCoordinator is not null
            && _runtimeSubscriptionCoordinator.DisconnectConsumer(topic, subscriptionName, consumerId))
        {
            return true;
        }

        bool disconnected = false;

        foreach (var strategy in _strategies)
            disconnected |= strategy.DisconnectConsumer(topic, subscriptionName, consumerId);

        return disconnected;
    }
}