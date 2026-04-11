namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Parameters for retiring a tenant (terminal state — cannot be undone).</summary>
public sealed record TenantRetirementRequest(string TenantId);
