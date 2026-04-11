namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Parameters for registering a new tenant.</summary>
public sealed record TenantRegistrationRequest(
    string  TenantId,
    string? TenantName,
    string  Tier = "Standard");
