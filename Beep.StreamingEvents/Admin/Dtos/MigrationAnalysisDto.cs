using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MigrationAnalysisDto
{
    public string                SourceBrokerType   { get; init; } = string.Empty;
    public DateTimeOffset        AnalysedAt         { get; init; }
    public int                   TopicCount         { get; init; }
    public int                   ConsumerGroupCount { get; init; }
    public long                  EstimatedMessages  { get; init; }
    public IReadOnlyList<string> Warnings           { get; init; } = [];
}
