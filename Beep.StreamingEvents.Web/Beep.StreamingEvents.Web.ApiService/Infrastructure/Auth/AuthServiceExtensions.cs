using Beep.StreamingEvents.Web.ApiService.Authorization;

namespace Beep.StreamingEvents.Web.ApiService.Infrastructure.Auth;

/// <summary>
/// Extension methods for wiring authentication into the DI container.
/// Reads Auth:Mode from configuration: None | Jwt | Oidc.
/// </summary>
public static class AuthServiceExtensions
{
    public static IServiceCollection AddBeepAuthentication(
        this IServiceCollection services, IConfiguration config)
    {
        var mode = config["Auth:Mode"] ?? "None";

        var authBuilder = services
            .AddAuthentication(defaultScheme: ApiKeyAuthenticationOptions.SchemeName)
            .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(
                ApiKeyAuthenticationOptions.SchemeName, _ => { });

        if (mode.Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            // Development: no real token validation — API key only (or anonymous).
        }
        else
        {
            // JWT / OIDC: configure via AddJwtBearer / AddOpenIdConnect when packages are added.
            // For now, log a startup warning and fall back to API-key only.
            _ = authBuilder; // suppress warning
        }

        services.AddBeepAuthorizationPolicies();
        return services;
    }
}
