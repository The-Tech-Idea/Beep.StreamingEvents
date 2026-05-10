using Microsoft.Extensions.Diagnostics.HealthChecks;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Web.ApiService.Infrastructure.Health;

/// <summary>
/// Verifies the in-memory storage provider is reachable by listing active streams.
/// </summary>
public sealed class StorageProviderHealthCheck : IHealthCheck
{
    private readonly IStreamStorageProvider _storage;

    public StorageProviderHealthCheck(IStreamStorageProvider storage)
        => _storage = storage;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var topics = await _storage.ListTopicsAsync(cancellationToken).ConfigureAwait(false);
            var data = new Dictionary<string, object>
            {
                ["topic_count"] = topics.Count
            };
            return HealthCheckResult.Healthy("Storage provider is accessible.", data);
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Storage provider check threw.", ex);
        }
    }
}
