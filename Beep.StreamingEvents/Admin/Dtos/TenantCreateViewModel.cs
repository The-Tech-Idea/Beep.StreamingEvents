using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record TenantCreateViewModel
{
    public string       TenantId                   { get; set; } = string.Empty;
    public string       Name                       { get; set; } = string.Empty;
    public string       Namespace                  { get; set; } = string.Empty;
    public List<string> AllowedTopics              { get; set; } = [];
    public int?         MaxPublishRatePerSecond    { get; set; }
    public int?         MaxConsumeRatePerSecond    { get; set; }
    public int?         MaxTopicsAllowed           { get; set; }
    public int?         MaxConcurrentConsumers     { get; set; }
    public int?         MaxChannelCapacityPerTopic { get; set; }
    public long?        MessageSizeLimitBytes      { get; set; }
}
