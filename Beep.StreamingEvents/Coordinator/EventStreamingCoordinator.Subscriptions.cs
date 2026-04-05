using System;
using System.Collections.Generic;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents
{
    public partial class EventStreamingCoordinator
    {
        // ─── Subscription queries (consumed by Admin layer) ─────────────────

        /// <summary>Lists all subscriptions across all managers, optionally filtered by topic.</summary>
        public IReadOnlyList<SubscriptionSummaryDto> ListSubscriptions(string? topicFilter) =>
            _subscriptionManager?.ListSubscriptions(topicFilter) ?? Array.Empty<SubscriptionSummaryDto>();

        /// <summary>Gets detailed information about a single subscription.</summary>
        public SubscriptionDetailDto? GetSubscriptionDetail(string topic, string subscriptionName) =>
            _subscriptionManager?.GetSubscriptionDetail(topic, subscriptionName);

        /// <summary>
        /// Pre-registers a subscription in the appropriate manager so it appears in listings.
        /// Returns true if registration succeeded, false if the type is unsupported or managers are not configured.
        /// </summary>
        public bool CreateSubscription(string topic, string subscriptionName, SubscriptionType type, int keySharedBuckets = 256) =>
            _subscriptionManager?.CreateSubscription(topic, subscriptionName, type, keySharedBuckets) ?? false;

        /// <summary>Removes a subscription from its manager.</summary>
        public bool DeleteSubscription(string topic, string subscriptionName) =>
            _subscriptionManager?.DeleteSubscription(topic, subscriptionName) ?? false;

        /// <summary>Disconnects a consumer from active runtime loops or, if idle, from the subscription managers.</summary>
        public bool DisconnectConsumer(string topic, string subscriptionName, string consumerId) =>
            _subscriptionManager?.DisconnectConsumer(topic, subscriptionName, consumerId) ?? false;
    }
}
