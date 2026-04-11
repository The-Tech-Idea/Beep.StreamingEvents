using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MetricDataPointDto
{
    public DateTimeOffset Timestamp { get; init; }
    public double         Value     { get; init; }
    public string         Label     { get; init; } = string.Empty;
}
