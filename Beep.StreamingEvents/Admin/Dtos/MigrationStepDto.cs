namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MigrationStepDto
{
    public int    Order       { get; init; }
    public string Description { get; init; } = string.Empty;
    public string Kind        { get; init; } = string.Empty;
    public string Status      { get; init; } = string.Empty;
}
