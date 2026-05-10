using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Beep.StreamingEvents.Web.ApiService.Infrastructure.Health;

/// <summary>
/// Verifies the API-key store is reachable and not throwing.
/// Uses a lightweight ListAsync call to confirm the store is functional.
/// </summary>
public sealed class ApiKeyStoreHealthCheck : IHealthCheck
{
    private readonly IApiKeyStore _keyStore;

    public ApiKeyStoreHealthCheck(IApiKeyStore keyStore)
        => _keyStore = keyStore;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var keys = await _keyStore.ListAsync(cancellationToken).ConfigureAwait(false);
            var data = new Dictionary<string, object>
            {
                ["key_count"] = keys.Count
            };
            return HealthCheckResult.Healthy("API-key store is accessible.", data);
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("API-key store check threw.", ex);
        }
    }
}
