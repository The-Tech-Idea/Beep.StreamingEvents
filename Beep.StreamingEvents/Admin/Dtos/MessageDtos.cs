using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Read DTOs ─────────────────────────────────────────────────────────────────

public sealed record MessageDto
{
    public string                                 Topic         { get; init; } = string.Empty;
    public int                                    Partition     { get; init; }
    public long                                   Offset        { get; init; }
    public string?                                Key           { get; init; }
    public string?                                Value         { get; init; } // JSON string or base64
    public string?                                ValueEncoding { get; init; } // "utf8" | "base64"
    public long                                   SizeBytes     { get; init; }
    public DateTimeOffset                         Timestamp     { get; init; }
    public IReadOnlyDictionary<string, string>    Headers       { get; init; } = new Dictionary<string, string>();
}

// ── Write view models ─────────────────────────────────────────────────────────

public sealed record MessageFilterViewModel
{
    public long             FromOffset    { get; set; } = 0;
    public int              PageSize      { get; set; } = 50;
    public string?          KeyFilter     { get; set; }
    public string?          ValueFilter   { get; set; }
    public DateTimeOffset?  FromTimestamp  { get; set; }
}

public sealed record ProduceMessageViewModel
{
    public string                    Topic       { get; set; } = string.Empty;
    public int?                      PartitionId { get; set; }
    public string?                   Key         { get; set; }
    public string                    Value       { get; set; } = string.Empty;
    public Dictionary<string,string> Headers     { get; set; } = [];
}
