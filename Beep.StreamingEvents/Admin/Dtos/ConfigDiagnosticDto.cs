namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConfigDiagnosticDto
{
    public string Severity     { get; init; } = string.Empty;
    public string Field        { get; init; } = string.Empty;
    public string Message      { get; init; } = string.Empty;
    public string SuggestedFix { get; init; } = string.Empty;
}
