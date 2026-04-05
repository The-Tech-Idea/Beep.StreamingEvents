using Microsoft.Extensions.Diagnostics.HealthChecks;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Web.ApiService.Infrastructure.Health;

/// <summary>
/// Checks that the EventStreamingCoordinator runtime is started.
/// This is a readiness probe only; it does not claim watchdog-backed node health.
/// </summary>
public sealed class StreamingNodeHealthCheck : IHealthCheck
{
    private readonly EventStreamingCoordinator _coordinator;

    public StreamingNodeHealthCheck(EventStreamingCoordinator coordinator)
        => _coordinator = coordinator;

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // GetHealth returns Unhealthy immediately when the coordinator is not running.
            var report = _coordinator.GetHealth("__health_probe__");

            return Task.FromResult(
                report.Status == StreamHealthStatus.Unhealthy
                    ? HealthCheckResult.Degraded("Streaming coordinator is not yet running.",
                          data: new Dictionary<string, object> { ["issues"] = string.Join("; ", report.Issues) })
                    : HealthCheckResult.Healthy("Streaming coordinator runtime is ready."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Streaming coordinator check threw.", ex));
        }
    }
}
