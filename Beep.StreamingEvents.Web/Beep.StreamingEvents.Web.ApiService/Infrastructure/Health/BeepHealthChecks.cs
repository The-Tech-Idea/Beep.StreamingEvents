namespace Beep.StreamingEvents.Web.ApiService.Infrastructure.Health;

/// <summary>
/// Extension methods that register Beep-specific health checks into the ASP.NET Core
/// health-check service. Call <c>AddBeepHealthChecks()</c> after
/// <c>AddServiceDefaults()</c> in Program.cs.
/// </summary>
public static class BeepHealthChecks
{
    /// <summary>
    /// Registers coordinator readiness, contributor-backed operational health,
    /// and API-key-store checks for the service-default health endpoints.
    /// </summary>
    public static IHealthChecksBuilder AddBeepHealthChecks(this IHealthChecksBuilder builder)
    {
        builder
            .AddCheck<StreamingNodeHealthCheck>(
                "streaming-coordinator",
                tags: ["live", "ready"])
            .AddCheck<OperationalContributorsHealthCheck>(
                "streaming-operations",
                tags: ["ready"])
            .AddCheck<ApiKeyStoreHealthCheck>(
                "api-key-store",
                tags: ["ready"]);

        return builder;
    }
}
