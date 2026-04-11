using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class TenantUsageDto
{
    public string                     TenantId                   { get; set; }
    public int                        TopicCount                 { get; set; }
    public long                       StorageBytes               { get; set; }
    public double                     CurrentMessagesPerSecond   { get; set; }
    public int                        ConsumerGroupCount         { get; set; }
    public Dictionary<string, double> UsagePercentages           { get; set; } = new();
}
