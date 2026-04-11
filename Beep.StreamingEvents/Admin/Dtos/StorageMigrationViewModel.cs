namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record StorageMigrationViewModel
{
    public string  SourceProviderName     { get; set; } = string.Empty;
    public string  TargetProviderName     { get; set; } = string.Empty;
    public string  TargetConnectionString { get; set; } = string.Empty;
    public bool    DryRun                 { get; set; }
    public string? Strategy               { get; set; }
}
