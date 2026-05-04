namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record PartitionLagDto
{
    public string Topic         { get; init; } = string.Empty;
    public int    Partition     { get; init; }
    public long   StartOffset   { get; init; }
    public long   CurrentOffset { get; init; }
    public long   EndOffset     { get; init; }
    public long   Lag           { get; init; }
}
