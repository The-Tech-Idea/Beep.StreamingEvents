using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record TopicDetailDto
{
    public string                              Name              { get; init; } = string.Empty;
    public int                                 PartitionCount    { get; init; }
    public int                                 ReplicationFactor { get; init; }
    public long                                MessageCount      { get; init; }
    public long                                TotalSizeBytes    { get; init; }
    public bool                                IsInternal        { get; init; }
    public DateTimeOffset?                     CreatedAt         { get; init; }
    public RetentionPolicyDto?                 RetentionPolicy   { get; init; }
    public IReadOnlyList<PartitionInfoDto>     Partitions        { get; init; } = [];
    public IReadOnlyDictionary<string, string> Config            { get; init; } = new Dictionary<string, string>();
}
