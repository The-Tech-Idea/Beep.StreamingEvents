using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class ContinuousQueryDto
{
    public string         QueryId     { get; set; } = string.Empty;
    public string         Name        { get; set; } = string.Empty;
    public string         QueryText   { get; set; } = string.Empty;
    public string         Kind        { get; set; } = string.Empty;
    public string?        OutputTopic { get; set; }
    public DateTimeOffset CreatedAt   { get; set; }
    public string         Status      { get; set; } = string.Empty;
}
