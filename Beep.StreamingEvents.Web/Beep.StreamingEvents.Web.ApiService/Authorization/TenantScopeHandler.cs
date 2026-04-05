using Microsoft.AspNetCore.Authorization;

namespace Beep.StreamingEvents.Web.ApiService.Authorization;

/// <summary>
/// Validates that the JWT/API-key principal has the requested tenant in its "tenant" claims.
/// Admins with no tenant claim are granted access to all tenants.
/// </summary>
public sealed class TenantScopeHandler : AuthorizationHandler<TenantScopeRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        TenantScopeRequirement requirement)
    {
        // Admins bypass tenant scope checks
        if (context.User.IsInRole(BeepAuthorizationPolicies.RoleAdmin))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        // Check if the principal has the tenant claim
        var tenantClaims = context.User.FindAll("tenant").Select(c => c.Value);
        if (tenantClaims.Any(t =>
                string.Equals(t, requirement.TenantId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "All", StringComparison.OrdinalIgnoreCase)))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
