using Microsoft.AspNetCore.Authorization;

namespace Beep.StreamingEvents.Web.ApiService.Authorization;

/// <summary>Requires that the authenticated principal has access to the specified tenant.</summary>
public sealed class TenantScopeRequirement : IAuthorizationRequirement
{
    public string TenantId { get; }
    public TenantScopeRequirement(string tenantId) => TenantId = tenantId;
}
