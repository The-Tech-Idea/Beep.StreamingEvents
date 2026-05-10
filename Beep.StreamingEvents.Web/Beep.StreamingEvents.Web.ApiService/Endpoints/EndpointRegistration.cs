using TheTechIdea.Beep.StreamandEvents.Admin;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

/// <summary>
/// Extension method that maps all Beep streaming admin endpoint groups onto the application.
/// Used in Program.cs: <c>app.MapAllBeepEndpoints();</c>
/// </summary>
public static class EndpointRegistration
{
    public static WebApplication MapAllBeepEndpoints(this WebApplication app)
    {
        app.MapClusterEndpoints();
        app.MapTopicEndpoints();
        app.MapConsumerGroupEndpoints();
        app.MapMessageEndpoints();
        app.MapReliabilityEndpoints();
        app.MapSchemaEndpoints();
        app.MapTenantEndpoints();
        app.MapMetricsEndpoints();
        app.MapStorageEndpoints();
        app.MapNodeRuntimeProfileEndpoints();
        app.MapAlertEndpoints();
        app.MapSecurityEndpoints();
        app.MapEncryptionEndpoints();
        app.MapConnectorEndpoints();
        app.MapFunctionEndpoints();
        app.MapSubscriptionEndpoints();
        app.MapGeoReplicationEndpoints();
        app.MapKvObjectStoreEndpoints();
        app.MapRateLimitQuotaSchedulingEndpoints();
        app.MapQueryEndpoints();
        app.MapMcpEndpoints();
        app.MapObservabilityEndpoints();

        // Prometheus text exposition endpoint at /metrics
        app.MapGet("/metrics", async (IStreamingAdminService svc, CancellationToken ct) =>
        {
            var result = await svc.GetCurrentMetricsAsync(ct).ConfigureAwait(false);
            var body   = result.IsSuccess && result.Value is not null
                ? Beep.StreamingEvents.Web.ApiService.PrometheusFormatter.FormatMetrics(result.Value)
                : string.Empty;
            return Results.Content(body, Beep.StreamingEvents.Web.ApiService.PrometheusFormatter.GetContentType());
        })
        .WithTags("Metrics")
        .WithSummary("Prometheus text exposition");

        return app;
    }
}
