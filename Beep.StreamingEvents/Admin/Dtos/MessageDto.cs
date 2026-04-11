using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MessageDto
{
    public string                              Topic         { get; init; } = string.Empty;
    public int                                 Partition     { get; init; }
    public long                                Offset        { get; init; }
    public string?                             Key           { get; init; }
    public string?                             Value         { get; init; }
    public string?                             ValueEncoding { get; init; }
    public long                                SizeBytes     { get; init; }
    public DateTimeOffset                      Timestamp     { get; init; }
    public IReadOnlyDictionary<string, string> Headers       { get; init; } = new Dictionary<string, string>();
}
