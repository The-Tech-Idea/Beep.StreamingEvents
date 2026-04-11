namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Parameters for setting a single key-value entry in a node runtime config file.</summary>
public sealed record SetNodeRuntimeConfigValueRequest(
    string  Key,
    string? Value,
    string? ConfigPath = null);
