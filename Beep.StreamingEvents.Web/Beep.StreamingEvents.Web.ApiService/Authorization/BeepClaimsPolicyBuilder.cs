using Microsoft.AspNetCore.Authorization;

namespace Beep.StreamingEvents.Web.ApiService.Authorization;

/// <summary>Registers all Beep role-based authorization policies into DI.</summary>
public static class BeepClaimsPolicyBuilder
{
    public static IServiceCollection AddBeepAuthorizationPolicies(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy(BeepAuthorizationPolicies.AdminOnly,
                p => p.RequireRole(BeepAuthorizationPolicies.RoleAdmin));

            options.AddPolicy(BeepAuthorizationPolicies.ProducerOrAdmin,
                p => p.RequireRole(
                    BeepAuthorizationPolicies.RoleProducer,
                    BeepAuthorizationPolicies.RoleAdmin));

            options.AddPolicy(BeepAuthorizationPolicies.ConsumerOrAbove,
                p => p.RequireRole(
                    BeepAuthorizationPolicies.RoleConsumer,
                    BeepAuthorizationPolicies.RoleProducer,
                    BeepAuthorizationPolicies.RoleAdmin));

            options.AddPolicy(BeepAuthorizationPolicies.ViewerOrAbove,
                p => p.RequireAuthenticatedUser());

            options.AddPolicy(BeepAuthorizationPolicies.SchemaAdminOrAdmin,
                p => p.RequireRole(
                    BeepAuthorizationPolicies.RoleSchemaAdmin,
                    BeepAuthorizationPolicies.RoleAdmin));
        });

        services.AddScoped<IAuthorizationHandler, TenantScopeHandler>();
        return services;
    }
}
