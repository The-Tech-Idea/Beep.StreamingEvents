using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record TopicCreateViewModel
{
    public string                     TopicName         { get; set; } = string.Empty;
    public int                        PartitionCount    { get; set; } = 1;
    public int                        ReplicationFactor { get; set; } = 1;
    public bool                       IsCompacted       { get; set; }
    public long?                      RetentionMs       { get; set; }
    public long?                      MaxSizeBytes      { get; set; }
    public long?                      MaxMessageCount   { get; set; }
    public Dictionary<string, string> Config            { get; set; } = [];
}
