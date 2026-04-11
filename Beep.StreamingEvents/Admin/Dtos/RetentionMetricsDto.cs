namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record RetentionMetricsDto(
    long TotalSegmentsDeleted,
    long TotalBytesFreed,
    long TotalCyclesRun);
