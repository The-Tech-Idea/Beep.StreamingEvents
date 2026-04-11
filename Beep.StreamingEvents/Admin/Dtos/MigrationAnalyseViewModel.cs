using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MigrationAnalyseViewModel
{
    public string                     SourceBrokerType { get; set; } = "Kafka";
    public string                     BootstrapServers { get; set; } = string.Empty;
    public Dictionary<string, string> Properties       { get; set; } = new();
}
