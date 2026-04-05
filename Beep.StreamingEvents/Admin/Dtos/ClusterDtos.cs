using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ClusterSummaryDto
{
    public string ClusterId                 { get; init; } = string.Empty;
    public int    NodeCount                 { get; init; }
    public string LeaderNodeId              { get; init; } = string.Empty;
    public int    TopicCount                { get; init; }
    public int    TotalPartitions           { get; init; }
    public double MessagesInPerSec          { get; init; }
    public double MessagesOutPerSec         { get; init; }
    public double BytesInPerSec             { get; init; }
    public double BytesOutPerSec            { get; init; }
    /// <summary>Partitions whose ISR count has fallen below the replication factor.</summary>
    public int    UnderReplicatedPartitions { get; init; }
    /// <summary>Partitions with no active leader (prefer-replica election pending).</summary>
    public int    OfflinePartitions         { get; init; }
    public IReadOnlyList<NodeSummaryDto> Nodes { get; init; } = [];
}

public sealed record NodeSummaryDto
{
    public string    NodeId                 { get; init; } = string.Empty;
    public string    Role                   { get; init; } = string.Empty;
    public string    Status                 { get; init; } = string.Empty;
    public string    Host                   { get; init; } = string.Empty;
    public int       Port                   { get; init; }
    public string    Url                    { get; init; } = string.Empty;
    public string?   Label                  { get; init; }
    public string?   LeaderUrl              { get; init; }
    public string    StorageProvider        { get; init; } = string.Empty;
    public int       ClusterSeedCount       { get; init; }
    public int       ReplicationFactor      { get; init; }
    public TimeSpan? Uptime                 { get; init; }
    public int       AssignedPartitionCount { get; init; }
    /// <summary>CPU utilisation 0–100. Null if not reported by the node.</summary>
    public double?   CpuPercent             { get; init; }
    /// <summary>Memory utilisation 0–100. Null if not reported by the node.</summary>
    public double?   MemoryPercent          { get; init; }
}

// ── Node health ───────────────────────────────────────────────────────────────

public sealed record NodeHealthDto
{
    public string          NodeId               { get; init; } = string.Empty;
    public string          Status               { get; init; } = string.Empty;
    public DateTime        Timestamp            { get; init; }
    public TimeSpan        Uptime               { get; init; }
    public int             TopicCount           { get; init; }
    public long            TotalMessagesIn      { get; init; }
    public long            TotalMessagesOut     { get; init; }
    public long            PendingMessages      { get; init; }
    public long            StoredBytes          { get; init; }
    public int             ActiveConsumerGroups { get; init; }
    public string?         ErrorMessage         { get; init; }
}

// ── ISR status ────────────────────────────────────────────────────────────────

public sealed record IsrStatusDto(
    IReadOnlyList<TopicPartitionIsrDto> Partitions);

public sealed record TopicPartitionIsrDto(
    string Topic,
    int Partition,
    long HighWatermark,
    IReadOnlyList<string> InSyncReplicas,
    IReadOnlyList<ReplicaLagDto> ReplicaLags);

public sealed record ReplicaLagDto(
    string FollowerId,
    long LeaderOffset,
    long FollowerOffset,
    long LagMessages,
    TimeSpan LagTime,
    bool InSync);
