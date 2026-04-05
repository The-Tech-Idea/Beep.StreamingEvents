using Microsoft.Extensions.Diagnostics.HealthChecks;
using TheTechIdea.Beep.StreamandEvents.Health;
using AspNetHealthCheckResult = Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult;
using AspNetHealthStatus = Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus;

namespace Beep.StreamingEvents.Web.ApiService.Infrastructure.Health;

/// <summary>
/// Aggregates the reusable Beep health contributors into one ASP.NET health check
/// so the API host reports the same storage, lag, DLQ, and system signals as the console.
/// </summary>
public sealed class OperationalContributorsHealthCheck : IHealthCheck
{
    private readonly IReadOnlyList<IHealthContributor> _contributors;

    public OperationalContributorsHealthCheck(IEnumerable<IHealthContributor> contributors)
    {
        _contributors = contributors.ToList();
    }

    public async Task<AspNetHealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (_contributors.Count == 0)
            return new AspNetHealthCheckResult(
                AspNetHealthStatus.Healthy,
                "No operational contributors registered.");

        var data = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        var overall = TheTechIdea.Beep.StreamandEvents.Health.HealthStatus.Healthy;

        foreach (var contributor in _contributors)
        {
            var result = await contributor.CheckAsync(cancellationToken).ConfigureAwait(false);
            if (result.Status > overall)
                overall = result.Status;

            var key = contributor.Name.Replace(' ', '-').ToLowerInvariant();
            data[$"{key}.status"] = result.Status.ToString();
            data[$"{key}.detail"] = result.Detail;
        }

        return overall switch
        {
            TheTechIdea.Beep.StreamandEvents.Health.HealthStatus.Healthy =>
                new AspNetHealthCheckResult(
                    AspNetHealthStatus.Healthy,
                    "Operational contributors are healthy.",
                    exception: null,
                    data: data),

            TheTechIdea.Beep.StreamandEvents.Health.HealthStatus.Warning =>
                new AspNetHealthCheckResult(
                    AspNetHealthStatus.Degraded,
                    "Operational contributors report warnings.",
                    exception: null,
                    data: data),

            _ => new AspNetHealthCheckResult(
                context.Registration.FailureStatus,
                "Operational contributors report failures.",
                exception: null,
                data: data),
        };
    }
}