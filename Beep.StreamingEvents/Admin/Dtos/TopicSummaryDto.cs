using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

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
