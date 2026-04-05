using System;

namespace TheTechIdea.Beep.StreamandEvents;

internal static class StreamConsumePrimitives
{
    public static BrokerSubscribeRequest CreateSubscribeRequest(
        SubscriptionDescriptor subscription,
        bool autoCommit)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        return CreateSubscribeRequest(
            subscription.TopicName,
            subscription.GroupPolicy?.GroupId,
            autoCommit,
            subscription.GroupPolicy?.MaxConcurrency ?? 1,
            subscription.SubscriptionType,
            subscription.SubscriptionName,
            subscription.KeySharedBuckets);
    }

    public static BrokerSubscribeRequest CreateSubscribeRequest(
        string topic,
        string consumerGroupId,
        bool autoCommit,
        int maxConcurrency = 1,
        SubscriptionType subscriptionType = default,
        string subscriptionName = null,
        int keySharedBuckets = 0)
    {
        return new BrokerSubscribeRequest
        {
            Topic = topic,
            ConsumerGroupId = consumerGroupId,
            AutoCommit = autoCommit,
            MaxConcurrency = maxConcurrency,
            SubscriptionType = subscriptionType,
            SubscriptionName = subscriptionName,
            KeySharedBuckets = keySharedBuckets
        };
    }

    public static ReceivedEvent<TPayload> CreateReceivedEvent<TPayload>(
        EventEnvelope<TPayload> envelope,
        IAckContext ackContext,
        string topic,
        int partitionId,
        long offset)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(ackContext);
        ArgumentNullException.ThrowIfNull(topic);

        return new ReceivedEvent<TPayload>
        {
            Envelope = envelope,
            AckContext = ackContext,
            Partition = new PartitionAssignment
            {
                Topic = topic,
                PartitionId = partitionId,
                Offset = offset
            }
        };
    }
}