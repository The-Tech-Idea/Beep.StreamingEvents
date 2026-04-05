using System;

namespace TheTechIdea.Beep.StreamandEvents.Engine;

internal readonly record struct SubscriptionDispatchDecision(bool IsBroadcast, int TargetIndex)
{
    public static SubscriptionDispatchDecision Broadcast() => new(true, -1);
    public static SubscriptionDispatchDecision Target(int targetIndex) => new(false, targetIndex);
}

internal static class SubscriptionRoutingRules
{
    public static bool CanAcquireExclusive(string? currentHolder, string subscriberId) =>
        currentHolder is null || string.Equals(currentHolder, subscriberId, StringComparison.Ordinal);

    public static SubscriptionDispatchDecision GetDispatchDecision(
        SubscriptionType type,
        int subscriberCount,
        long sequence,
        string? messageKey,
        int keySharedBuckets)
    {
        if (subscriberCount <= 0)
            return SubscriptionDispatchDecision.Broadcast();

        return type switch
        {
            SubscriptionType.ConsumerGroup => SubscriptionDispatchDecision.Broadcast(),
            SubscriptionType.Exclusive => SubscriptionDispatchDecision.Target(0),
            SubscriptionType.Shared => SubscriptionDispatchDecision.Target(NormalizeIndex(sequence, subscriberCount)),
            SubscriptionType.Failover => SubscriptionDispatchDecision.Target(0),
            SubscriptionType.KeyShared => SubscriptionDispatchDecision.Target(
                NormalizeIndex(KeySharedRouter.GetBucket(messageKey, keySharedBuckets), subscriberCount)),
            _ => SubscriptionDispatchDecision.Broadcast()
        };
    }

    private static int NormalizeIndex(long value, int count)
    {
        var normalized = value % count;
        if (normalized < 0)
            normalized += count;
        return (int)normalized;
    }
}