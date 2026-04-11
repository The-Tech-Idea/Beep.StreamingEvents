namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConnectorTypeDto
{
    public string  Name        { get; init; } = string.Empty;
    public string  Direction   { get; init; } = string.Empty;
    public string? Description { get; init; }
}
