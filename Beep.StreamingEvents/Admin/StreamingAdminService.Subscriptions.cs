using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // ─── Phase 3b – Subscriptions (delegates to subscription service) ───────

    public Task<OperationResult<IReadOnlyList<SubscriptionSummaryDto>>> ListSubscriptionsAsync(
        string? topicFilter, CancellationToken ct = default)
    {
        var summaries = _subscriptionManagementService.ListSubscriptions(topicFilter);
        return Task.FromResult(OperationResult<IReadOnlyList<SubscriptionSummaryDto>>.Ok(summaries));
    }

    public Task<OperationResult<SubscriptionDetailDto>> GetSubscriptionDetailAsync(
        string topic, string subscriptionName, CancellationToken ct = default)
    {
        var detail = _subscriptionManagementService.GetSubscriptionDetail(topic, subscriptionName);
        return detail != null
            ? Task.FromResult(OperationResult<SubscriptionDetailDto>.Ok(detail))
            : Task.FromResult(OperationResult<SubscriptionDetailDto>.NotFound(
                $"Subscription '{subscriptionName}' not found on topic '{topic}'."));
    }

    public Task<OperationResult<SubscriptionSummaryDto>> CreateSubscriptionAsync(
        CreateSubscriptionViewModel vm, CancellationToken ct = default)
    {
        bool registered = _subscriptionManagementService.CreateSubscription(vm.Topic, vm.SubscriptionName, vm.Type, vm.KeySharedBuckets);

        _logger.LogInformation("Subscription created: {Topic}/{Name} type={Type} registered={Registered}",
            vm.Topic, vm.SubscriptionName, vm.Type, registered);

        if (!registered)
            return Task.FromResult(OperationResult<SubscriptionSummaryDto>.Fail(
                $"Failed to register subscription '{vm.SubscriptionName}' — manager for {vm.Type} is not configured.", 501));

        var summary = new SubscriptionSummaryDto
        {
            Topic = vm.Topic,
            SubscriptionName = vm.SubscriptionName,
            Type = vm.Type.ToString(),
            ConsumerCount = 0,
            State = "Idle"
        };

        return Task.FromResult(OperationResult<SubscriptionSummaryDto>.Ok(summary));
    }

    public Task<OperationResult<bool>> DeleteSubscriptionAsync(
        string topic, string subscriptionName, CancellationToken ct = default)
    {
        bool deleted = _subscriptionManagementService.DeleteSubscription(topic, subscriptionName);

        _logger.LogInformation("Subscription deleted: {Topic}/{Name} (found={Found})",
            topic, subscriptionName, deleted);

        return Task.FromResult(deleted
            ? OperationResult<bool>.Ok(true)
            : OperationResult<bool>.NotFound(
                $"Subscription '{subscriptionName}' not found on topic '{topic}'."));
    }

    public Task<OperationResult<bool>> DisconnectConsumerAsync(
        string topic, string subscriptionName, string consumerId, CancellationToken ct = default)
    {
        bool disconnected = _subscriptionManagementService.DisconnectConsumer(topic, subscriptionName, consumerId);

        _logger.LogInformation("Consumer disconnected: {Consumer} from {Topic}/{Name}",
            consumerId, topic, subscriptionName);

        return Task.FromResult(OperationResult<bool>.Ok(disconnected));
    }
}
