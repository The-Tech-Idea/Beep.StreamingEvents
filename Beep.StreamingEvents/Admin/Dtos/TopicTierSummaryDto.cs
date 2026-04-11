namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record TopicTierSummaryDto(
    string TopicName,
    int    HotSegments,  long HotSizeBytes,
    int    WarmSegments, long WarmSizeBytes,
    int    ColdSegments, long ColdSizeBytes,
    int    ArchiveSegments, long ArchiveSizeBytes);
