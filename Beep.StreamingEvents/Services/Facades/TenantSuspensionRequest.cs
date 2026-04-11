namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Parameters for suspending an active tenant.</summary>
public sealed record TenantSuspensionRequest(
    string TenantId,
    string Reason);
