namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record LineageEdgeDto
{
    public string SourceId { get; init; } = string.Empty;
    public string TargetId { get; init; } = string.Empty;
    public string Label    { get; init; } = string.Empty;
}
