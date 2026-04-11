namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Parameters for switching the active storage provider on a running or stopped node.</summary>
public sealed record SwitchNodeStorageProviderRequest(
    string  Provider,
    string? Connection  = null,
    bool    Hot         = false,
    string? ConfigPath  = null);
