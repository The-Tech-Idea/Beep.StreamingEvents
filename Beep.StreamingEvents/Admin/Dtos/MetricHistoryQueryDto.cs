using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MetricHistoryQueryDto
{
    public string         MetricName { get; set; } = string.Empty;
    public DateTimeOffset From       { get; set; }
    public DateTimeOffset To         { get; set; }
    public string         Resolution { get; set; } = "raw";
}
