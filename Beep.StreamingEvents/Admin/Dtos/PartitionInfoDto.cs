using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record PartitionInfoDto
{
    public int                   PartitionId      { get; init; }
    public string                LeaderNodeId     { get; init; } = string.Empty;
    public IReadOnlyList<string> ReplicaNodeIds   { get; init; } = [];
    public IReadOnlyList<string> InSyncReplicaIds { get; init; } = [];
    public long                  StartOffset      { get; init; }
    public long                  EndOffset        { get; init; }
    public long                  MessageCount     { get; init; }
}
