namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record TierDistributionDto
{
    public string Topic           { get; init; } = string.Empty;
    public int    HotSegments     { get; init; }
    public long   HotSizeBytes    { get; init; }
    public int    WarmSegments    { get; init; }
    public long   WarmSizeBytes   { get; init; }
    public int    ColdSegments    { get; init; }
    public long   ColdSizeBytes   { get; init; }
    public int    ArchiveSegments { get; init; }
    public long   ArchiveSizeBytes { get; init; }
}
