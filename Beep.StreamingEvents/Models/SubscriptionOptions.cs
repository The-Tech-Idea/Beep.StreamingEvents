using System;

namespace TheTechIdea.Beep.StreamandEvents.Models;

/// <summary>
/// Options for creating a subscription. Controls delivery behavior, initial position, and type-specific settings.
/// </summary>
public sealed class SubscriptionOptions
{
    /// <summary>The subscription type controlling message delivery.</summary>
    public SubscriptionType Type { get; set; } = SubscriptionType.ConsumerGroup;

    /// <summary>Subscription name (used for tracking and identification).</summary>
    public string SubscriptionName { get; set; } = string.Empty;

    /// <summary>For KeyShared: number of hash buckets for key routing. Default 256.</summary>
    public int KeySharedBuckets { get; set; } = 256;

    /// <summary>Initial position when no committed offset exists: "earliest" or "latest".</summary>
    public string InitialPosition { get; set; } = "latest";

    /// <summary>For Failover: heartbeat interval to detect consumer failure.</summary>
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>For Failover: timeout before declaring a consumer dead and promoting standby.</summary>
    public TimeSpan FailoverTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>For Shared: maximum number of messages in-flight per consumer before backpressure.</summary>
    public int MaxInFlight { get; set; } = 100;
}
