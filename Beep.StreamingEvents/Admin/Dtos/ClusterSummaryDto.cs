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
    public int    UnderReplicatedPartitions { get; init; }
    public int    OfflinePartitions         { get; init; }
    public IReadOnlyList<NodeSummaryDto> Nodes { get; init; } = [];
}
