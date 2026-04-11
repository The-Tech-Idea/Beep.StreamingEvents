using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Engine DTOs — extracted from ClusterMetadataStore, ConsumerGroupCoordinator,
    //  and ClusterController to a single shared file.
    // ══════════════════════════════════════════════════════════════════════════

    // ── ClusterMetadataStore DTOs ────────────────────────────────────────────

    /// <summary>
    /// Controller-owned membership state for a node.
    /// Distinct from <see cref="NodeStatus"/>, which describes runtime health.
    /// </summary>
    public enum NodeMembershipState
    {
        Provisioned,
        Joining,
        Active,
        Draining,
        Stopped,
        Faulted,
        Removed
    }

    /// <summary>Registration record for a node in the cluster.</summary>
    public sealed class NodeRegistration
    {
        public string NodeId { get; init; }
        public string? ClusterId { get; init; }
        public NodeRole Role { get; init; }
        public NodeStatus RuntimeStatus { get; set; } = NodeStatus.Created;
        public NodeMembershipState MembershipState { get; set; } = NodeMembershipState.Provisioned;
        public long Incarnation { get; set; }
        public string Endpoint { get; init; } = string.Empty;
        public DateTime LastHeartbeat { get; set; }
        public DateTime RegisteredAt { get; init; } = DateTime.UtcNow;

        /// <summary>
        /// Backward-compatible alias over <see cref="RuntimeStatus"/>.
        /// Keep runtime health and membership semantics separate in new code.
        /// </summary>
        public NodeStatus Status
        {
            get => RuntimeStatus;
            set => RuntimeStatus = value;
        }

        /// <summary>
        /// Whether this node can currently participate in assignments.
        /// </summary>
        public bool CanServeAssignments =>
            MembershipState == NodeMembershipState.Active && RuntimeStatus == NodeStatus.Running;
    }

    /// <summary>Metadata for a topic managed by the cluster.</summary>
    public sealed class ClusterTopicMetadata
    {
        public string TopicName { get; init; }
        public int PartitionCount { get; init; }
        public int ReplicationFactor { get; init; }
        public TopicStorageConfig StorageConfig { get; init; }
        public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    }

    /// <summary>Raised when the metadata store version changes.</summary>
    public sealed class MetadataChangedEventArgs : EventArgs
    {
        public int NewVersion { get; init; }
        public string ChangeDescription { get; init; }
        public DateTime Timestamp { get; init; } = DateTime.UtcNow;
    }

    // ── ConsumerGroupCoordinator DTOs ────────────────────────────────────────

    /// <summary>Lifecycle state of a consumer group.</summary>
    public enum GroupStatus
    {
        Empty,
        PreparingRebalance,
        CompletingRebalance,
        Stable,
        Dead
    }

    /// <summary>A member within a consumer group.</summary>
    public sealed class ConsumerMember
    {
        public string ConsumerId { get; init; }
        public IReadOnlyList<string> SubscribedTopics { get; init; }
        public DateTime LastHeartbeat { get; set; }
        public int MemberGeneration { get; set; }
    }

    /// <summary>Result returned to a consumer after joining a group.</summary>
    public sealed class JoinGroupResult
    {
        public int Generation { get; init; }
        public string LeaderId { get; init; }
        public IReadOnlyList<(string topic, int partition)> AssignedPartitions { get; init; }
        public GroupStatus GroupStatus { get; init; }
    }

    /// <summary>Result of a consumer heartbeat.</summary>
    public sealed class HeartbeatResult
    {
        public bool ShouldRejoin { get; init; }
        public int CurrentGeneration { get; init; }
    }

    /// <summary>Summary info for a consumer group (cluster-level).</summary>
    public sealed class ClusterConsumerGroupInfo
    {
        public string GroupId { get; init; }
        public GroupStatus Status { get; init; }
        public int Generation { get; init; }
        public int MemberCount { get; init; }
        public string CoordinatorNodeId { get; init; }
    }

    // ── ClusterController DTOs ───────────────────────────────────────────────

    /// <summary>Raised after a rebalance completes.</summary>
    public sealed class RebalanceCompletedEventArgs : EventArgs
    {
        public RebalanceReason Reason { get; init; }
        public int PartitionsMoved { get; init; }
        public int NewMetadataVersion { get; init; }
        public DateTime Timestamp { get; init; } = DateTime.UtcNow;
    }

    /// <summary>Raised after failover for a dead node completes.</summary>
    public sealed class NodeFailoverEventArgs : EventArgs
    {
        public string FailedNodeId { get; init; }
        public int PartitionsReassigned { get; init; }
        public int ConsumerGroupsReassigned { get; init; }
        public DateTime Timestamp { get; init; } = DateTime.UtcNow;
    }
}
