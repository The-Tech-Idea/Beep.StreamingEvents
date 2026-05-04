using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MessageFilterViewModel
{
    public long            FromOffset    { get; set; } = 0;
    public int             PageSize      { get; set; } = 50;
    public string?         KeyFilter     { get; set; }
    public string?         ValueFilter   { get; set; }
    public string?         HeaderFilter  { get; set; }
    public DateTimeOffset? FromTimestamp { get; set; }
    public DateTimeOffset? ToTimestamp   { get; set; }
}
