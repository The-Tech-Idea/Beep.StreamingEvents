using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class ObservabilityEndpoints
{
    public static IEndpointRouteBuilder MapObservabilityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Observability).WithTags("Observability");

        // ── Capability Discovery ──────────────────────────────────────────

        group.MapGet("/capabilities", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetCapabilitiesAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetAdminCapabilities")
        .WithSummary("Get runtime-discoverable admin capability status by feature area");

        // ── Metric History ─────────────────────────────────────────────────

        group.MapPost("/metrics/history", async (MetricHistoryQueryDto query, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetMetricHistoryAsync(query, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetMetricHistory")
        .WithSummary("Query time-series metric history with optional downsampling");

        group.MapGet("/metrics/available", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetAvailableMetricsAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetAvailableMetrics")
        .WithSummary("List metric names that have recorded history");

        // ── Lineage ────────────────────────────────────────────────────────

        group.MapGet("/lineage", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetLineageGraphAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetLineageGraph")
        .WithSummary("Get the full data-flow lineage graph");

        group.MapGet("/lineage/topic/{topicId}", async (string topicId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetTopicLineageAsync(topicId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetTopicLineage")
        .WithSummary("Get lineage sub-graph for a specific topic");

        group.MapGet("/lineage/mermaid", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetLineageMermaidAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Content(result.Value!.Mermaid, "text/plain") : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetLineageMermaid")
        .WithSummary("Export the lineage graph as a Mermaid diagram");

        // ── Alert History ──────────────────────────────────────────────────

        group.MapGet("/alerts/history", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetAlertHistoryAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetAlertHistory")
        .WithSummary("Get alert firing history");

        // ── Playground ─────────────────────────────────────────────────────

        group.MapPost("/playground/start", async (PlaygroundStartViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.StartPlaygroundAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("StartPlayground")
        .WithSummary("Start an in-memory playground with demo topics and sample data");

        group.MapPost("/playground/stop", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.StopPlaygroundAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("StopPlayground")
        .WithSummary("Stop the running playground session");

        // ── Config Validation ──────────────────────────────────────────────

        group.MapPost("/config/validate", async (ConfigValidationRequestDto request, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ValidateConfigAsync(request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ValidateConfig")
        .WithSummary("Validate a streaming config JSON payload");

        // ── Migration ──────────────────────────────────────────────────────

        group.MapPost("/migration/analyse", async (MigrationAnalyseViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AnalyseMigrationSourceAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("AnalyseMigrationSource")
        .WithSummary("Analyse a source broker for migration planning");

        return app;
    }
}
