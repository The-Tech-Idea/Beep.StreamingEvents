namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Human-readable explanation for a single setting within a starter profile.</summary>
public sealed record NodeRuntimeStarterSettingExplanation(
    string Label,
    string Value,
    string Reason);
