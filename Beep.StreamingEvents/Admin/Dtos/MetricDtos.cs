using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record StreamMetricDto
{
    public string                              Name      { get; init; } = string.Empty;
    public double                              Value     { get; init; }
    public string                              Unit      { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, string>  Labels    { get; init; } = new Dictionary<string, string>();
    public DateTimeOffset                      Timestamp { get; init; }
}

public sealed record MetricSeriesDto
{
    public string                                MetricName { get; init; } = string.Empty;
    public IReadOnlyList<MetricDataPointDto>      Points     { get; init; } = [];
}

public sealed record MetricDataPointDto
{
    public DateTimeOffset Timestamp { get; init; }
    public double         Value     { get; init; }
    public string         Label     { get; init; } = string.Empty;
}
