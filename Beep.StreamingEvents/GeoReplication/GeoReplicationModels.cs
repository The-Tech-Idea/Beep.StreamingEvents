using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.GeoReplication;

// ── Enums ────────────────────────────────────────────────────────────────────

/// <summary>
/// Replication topology between clusters.
/// </summary>
public enum ReplicationMode
{
    /// <summary>One primary (read/write), mirrors are read-only replicas.</summary>
    ActivePassive = 0,

    /// <summary>Multiple clusters accept writes; conflict resolution applied on receive.</summary>
    ActiveActive = 1,

    /// <summary>Per-topic inclusion/exclusion rules — not all topics replicated.</summary>
    Selective = 2
}

/// <summary>
/// Strategy applied when the same logical event arrives from multiple clusters.
/// </summary>
public enum ConflictResolution
{
    /// <summary>Keep the event with the latest <c>OccurredAt</c> timestamp.</summary>
    LastWriterWins = 0,

    /// <summary>Events originating from the designated primary cluster always win.</summary>
    OriginClusterWins = 1,

    /// <summary>Delegate to a user-provided <see cref="IConflictResolver"/>.</summary>
    Custom = 2
}

/// <summary>
/// Role of a cluster within a replication topology.
/// </summary>
public enum ClusterRole
{
    /// <summary>Accepts writes and replicates outbound.</summary>
    Primary = 0,

    /// <summary>Read-only replica receiving inbound replication.</summary>
    Mirror = 1,

    /// <summary>Active-active peer — both reads and writes, bidirectional replication.</summary>
    Peer = 2
}

/// <summary>
/// Health state of a remote cluster as observed by the local registry.
/// </summary>
public enum ClusterHealthState
{
    Unknown = 0,
    Healthy = 1,
    Degraded = 2,
    Unreachable = 3
}

// ── Models ───────────────────────────────────────────────────────────────────

/// <summary>
/// Defines a single replication policy between a source and target cluster.
/// </summary>
public sealed class ReplicationPolicyConfig
{
    public string PolicyName { get; set; } = string.Empty;
    public string SourceClusterId { get; set; } = string.Empty;
    public string TargetClusterId { get; set; } = string.Empty;
    public ReplicationMode Mode { get; set; } = ReplicationMode.ActivePassive;

    /// <summary>Topics to replicate. Empty means all topics.</summary>
    public List<string> Topics { get; set; } = new();

    /// <summary>Topics explicitly excluded from replication.</summary>
    public List<string> ExcludeTopics { get; set; } = new();

    public ConflictResolution ConflictStrategy { get; set; } = ConflictResolution.LastWriterWins;

    /// <summary>How often the replication loop polls for new messages.</summary>
    public TimeSpan SyncInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Maximum messages per replication batch.</summary>
    public int MaxBatchSize { get; set; } = 1000;

    /// <summary>Whether this policy is currently active.</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Identifies a remote cluster and how to reach it.
/// </summary>
public sealed class ClusterEndpoint
{
    public string ClusterId { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public ClusterRole Role { get; set; } = ClusterRole.Primary;

    /// <summary>
    /// Authentication token used when communicating with this cluster.
    /// In production, prefer mTLS or a secret provider over raw tokens.
    /// </summary>
    public string AuthToken { get; set; } = string.Empty;
}

/// <summary>
/// Runtime snapshot of a cluster's health as observed by the local registry.
/// </summary>
public sealed class ClusterHealthInfo
{
    public string ClusterId { get; set; } = string.Empty;
    public ClusterHealthState State { get; set; } = ClusterHealthState.Unknown;
    public DateTimeOffset LastHeartbeat { get; set; }
    public int ConsecutiveFailures { get; set; }
    public TimeSpan? LastRoundTripTime { get; set; }
}

/// <summary>
/// Per-policy replication offset tracking.
/// </summary>
public sealed class ReplicationOffset
{
    public string PolicyName { get; set; } = string.Empty;
    public string Topic { get; set; } = string.Empty;
    public int Partition { get; set; }
    public long Offset { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
