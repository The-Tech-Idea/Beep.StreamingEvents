using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MetricHistoryDto
{
    public string                            MetricName { get; init; } = string.Empty;
    public string                            Resolution { get; init; } = string.Empty;
    public IReadOnlyList<MetricDataPointDto> Points     { get; init; } = [];
}
