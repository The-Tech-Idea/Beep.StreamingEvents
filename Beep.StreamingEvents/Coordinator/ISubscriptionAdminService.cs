using System.Collections.Generic;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents;

public interface ISubscriptionAdminService
{
    IReadOnlyList<SubscriptionSummaryDto> ListSubscriptions(string? topicFilter);
    SubscriptionDetailDto? GetSubscriptionDetail(string topic, string subscriptionName);
    bool CreateSubscription(string topic, string subscriptionName, SubscriptionType type, int keySharedBuckets = 256);
    bool DeleteSubscription(string topic, string subscriptionName);
    bool DisconnectConsumer(string topic, string subscriptionName, string consumerId);
}