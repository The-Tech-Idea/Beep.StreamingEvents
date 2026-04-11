namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record RestoreRequestViewModel
{
    public string  BackupId         { get; set; } = string.Empty;
    public string? RestoreMode      { get; set; }
    public string? TargetProviderId { get; set; }
    public bool    DryRun           { get; set; }
}
