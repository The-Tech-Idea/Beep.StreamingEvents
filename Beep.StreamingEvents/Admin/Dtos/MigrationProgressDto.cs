namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MigrationProgressDto
{
    public string MigrationId          { get; init; } = string.Empty;
    public string SourceProvider       { get; init; } = string.Empty;
    public string TargetProvider       { get; init; } = string.Empty;
    public int    ProgressPercent      { get; init; }
    public string Status               { get; init; } = string.Empty;
    public string CurrentTopic         { get; init; } = string.Empty;
    public int    CurrentPartition     { get; init; }
    public int    EstimatedSecondsLeft { get; init; }
}
