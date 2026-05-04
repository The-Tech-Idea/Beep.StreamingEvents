namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class ClusterConfigDto
{
    public string? ClusterId { get; init; }
    public string? SourceNodeId { get; init; }
    public string? SourceNodeRole { get; init; }
    public int RegisteredNodeCount { get; init; }
    public int ManagedNodeCount { get; init; }
    public int ReplicationFactor { get; init; } = 1;
    public int MinInSyncReplicas { get; init; } = 1;
    public bool EnableAutoFailover { get; init; } = true;
    public bool AllowUncleanLeaderElection { get; init; }
    public int DefaultPartitionCount { get; init; } = 4;
    public int DefaultTopicReplicationFactor { get; init; } = 1;
    public string DefaultTopicRetentionPeriod { get; init; } = "7d";
    public bool DefaultTopicIsCompacted { get; init; }
    public long? StorageFileSegmentMaxBytes { get; init; }
    public int? StorageFileIndexInterval { get; init; }
}

public sealed class ClusterConfigUpdateDto
{
    public string? SourceNodeId { get; init; }
    public string? ClusterId { get; init; }
    public int ReplicationFactor { get; init; } = 1;
    public int MinInSyncReplicas { get; init; } = 1;
    public bool EnableAutoFailover { get; init; } = true;
    public bool AllowUncleanLeaderElection { get; init; }
    public int DefaultPartitionCount { get; init; } = 4;
    public int DefaultTopicReplicationFactor { get; init; } = 1;
    public string? DefaultTopicRetentionPeriod { get; init; } = "7d";
    public bool DefaultTopicIsCompacted { get; init; }
    public long? StorageFileSegmentMaxBytes { get; init; }
    public int? StorageFileIndexInterval { get; init; }
}