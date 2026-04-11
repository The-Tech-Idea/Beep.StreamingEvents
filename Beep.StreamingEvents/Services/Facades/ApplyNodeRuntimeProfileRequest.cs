namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Parameters for applying a node runtime profile to a configuration file.</summary>
public sealed record ApplyNodeRuntimeProfileRequest(
    NodeRuntimeProfileDefinition Profile,
    string                        OutputPath,
    bool                          DryRun = false);
