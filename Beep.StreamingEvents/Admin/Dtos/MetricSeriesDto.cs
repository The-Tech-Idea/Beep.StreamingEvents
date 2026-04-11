using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MetricSeriesDto
{
    public string                              MetricName { get; init; } = string.Empty;
    public IReadOnlyList<MetricDataPointDto>   Points     { get; init; } = [];
}
