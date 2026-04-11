namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record SwitchStorageProviderViewModel
{
    public string ProviderName     { get; set; } = string.Empty;
    public string ConnectionString { get; set; } = string.Empty;
    public bool   GracefulShutdown { get; set; }
}
