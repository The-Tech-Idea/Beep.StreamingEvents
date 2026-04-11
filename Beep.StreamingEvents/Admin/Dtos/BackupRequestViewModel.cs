namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record BackupRequestViewModel
{
    public string  StoragePath { get; set; } = string.Empty;
    public string? Label       { get; set; }
    public string? Scope       { get; set; }
    public string? Compression { get; set; }
    public string? Destination { get; set; }
}
