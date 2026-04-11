using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ResetOffsetViewModel
{
    public string          GroupId   { get; set; } = string.Empty;
    public string          Topic     { get; set; } = string.Empty;
    public string          Target    { get; set; } = "Earliest";
    public long?           Offset    { get; set; }
    public DateTimeOffset? Timestamp { get; set; }
}
