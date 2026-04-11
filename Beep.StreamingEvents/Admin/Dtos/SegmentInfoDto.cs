using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record SegmentInfoDto
{
    public string          FileName        { get; init; } = string.Empty;
    public long            SizeBytes       { get; init; }
    public DateTimeOffset? OldestMessageAt { get; init; }
    public DateTimeOffset? NewestMessageAt { get; init; }
    public string          Topic           { get; init; } = string.Empty;
    public int             Partition       { get; init; }
    public string          CurrentTier     { get; init; } = "Hot";
    public DateTimeOffset? MigratedAt      { get; init; }
    public string?         TierLocation    { get; init; }
    public bool            IsCompressed    { get; init; }
}
