using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Read DTOs ─────────────────────────────────────────────────────────────────

public sealed record TopicSummaryDto
{
    public string          Name              { get; init; } = string.Empty;
    public int             PartitionCount    { get; init; }
    public int             ReplicationFactor { get; init; }
    public long            MessageCount      { get; init; }
    public long            TotalSizeBytes    { get; init; }
    public bool            IsInternal        { get; init; }
    public DateTimeOffset? CreatedAt         { get; init; }
}

public sealed record TopicDetailDto
{
    public string                                   Name              { get; init; } = string.Empty;
    public int                                      PartitionCount    { get; init; }
    public int                                      ReplicationFactor { get; init; }
    public long                                     MessageCount      { get; init; }
    public long                                     TotalSizeBytes    { get; init; }
    public bool                                     IsInternal        { get; init; }
    public DateTimeOffset?                          CreatedAt         { get; init; }
    public RetentionPolicyDto?                      RetentionPolicy   { get; init; }
    public IReadOnlyList<PartitionInfoDto>          Partitions        { get; init; } = [];
    public IReadOnlyDictionary<string, string>      Config            { get; init; } = new Dictionary<string, string>();
}

public sealed record PartitionInfoDto
{
    public int                    PartitionId      { get; init; }
    public string                 LeaderNodeId     { get; init; } = string.Empty;
    public IReadOnlyList<string>  ReplicaNodeIds   { get; init; } = [];
    public IReadOnlyList<string>  InSyncReplicaIds { get; init; } = [];
    public long                   StartOffset      { get; init; }
    public long                   EndOffset        { get; init; }
    public long                   MessageCount     { get; init; }
}

// ── Retention DTO ─────────────────────────────────────────────────────────────

/// <summary>
/// Structured retention policy returned by admin APIs.
/// </summary>
public sealed record RetentionPolicyDto
{
    /// <summary>Maximum age in milliseconds. Null = no time-based retention.</summary>
    public long?   MaxAgeMs         { get; init; }
    /// <summary>Maximum total size in bytes. Null = no size limit.</summary>
    public long?   MaxSizeBytes     { get; init; }
    /// <summary>Maximum messages per partition. Null = no count limit.</summary>
    public long?   MaxMessageCount  { get; init; }
    /// <summary>Cleanup mode: Delete, Compact, or Tiered.</summary>
    public string  CleanupMode      { get; init; } = "Delete";
}

// ── Write view models ─────────────────────────────────────────────────────────

public sealed record TopicCreateViewModel
{
    public string                    TopicName         { get; set; } = string.Empty;
    public int                       PartitionCount    { get; set; } = 1;
    public int                       ReplicationFactor { get; set; } = 1;
    public bool                      IsCompacted       { get; set; }
    public long?                     RetentionMs       { get; set; }
    public long?                     MaxSizeBytes      { get; set; }
    public long?                     MaxMessageCount   { get; set; }
    public Dictionary<string,string> Config            { get; set; } = [];
}
