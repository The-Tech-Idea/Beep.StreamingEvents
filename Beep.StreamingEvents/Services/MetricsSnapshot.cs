using System;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// A point-in-time snapshot of key stream engine metrics.
/// </summary>
public sealed record MetricsSnapshot(
    string   NodeId,
    DateTime CollectedAt,
    long     TotalMessagesIn,
    long     TotalMessagesOut,
    long     PendingMessages,
    long     StoredBytes,
    int      TopicCount,
    int      ActiveConsumerGroups,
    int      TotalNodes,
    int      HealthyNodes,
    int      FaultedNodes,
    long     OutboxPending,
    long     DlqTotal,
    TimeSpan Uptime
);
