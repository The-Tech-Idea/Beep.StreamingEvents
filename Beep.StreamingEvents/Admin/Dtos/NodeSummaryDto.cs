using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record NodeSummaryDto
{
    public string    NodeId                 { get; init; } = string.Empty;
    public string?   ClusterId              { get; init; }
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
    public double?   CpuPercent             { get; init; }
    public double?   MemoryPercent          { get; init; }
}
