using System.Collections.Generic;
using System.Linq;
using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class MetricsEndpoints
{
    public static IEndpointRouteBuilder MapMetricsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Metrics).WithTags("Metrics");

        group.MapGet("", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetCurrentMetricsAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetCurrentMetrics")
        .WithSummary("Get current topic metrics snapshot");

        group.MapGet("/series", async (
            string[] metrics,
            IStreamingAdminService service,
            CancellationToken ct) =>
        {
            var requested = metrics
                .Where(metric => !string.IsNullOrWhiteSpace(metric))
                .Distinct(System.StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (requested.Length == 0)
                return Results.Ok(new Dictionary<string, MetricSeriesDto>());

            var series = new Dictionary<string, MetricSeriesDto>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var metric in requested)
            {
                var result = await service.GetMetricSeriesAsync(metric, ct).ConfigureAwait(false);
                if (!result.IsSuccess || result.Value is null)
                    return Results.Problem(result.ErrorMessage ?? $"Failed to load metric series '{metric}'", statusCode: result.StatusCode);

                series[metric] = result.Value;
            }

            return Results.Ok(series);
        })
        .WithName("GetMetricSeriesBatch")
        .WithSummary("Get multiple metric series in one request");

        group.MapGet("/{metricName}", async (
            string metricName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetMetricSeriesAsync(metricName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetMetricSeries")
        .WithSummary("Get metric data points for a named metric");

        return app;
    }
}
