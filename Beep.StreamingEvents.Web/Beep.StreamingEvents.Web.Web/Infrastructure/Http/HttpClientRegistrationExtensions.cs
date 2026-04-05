using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Microsoft.Extensions.Http.Resilience;

namespace Beep.StreamingEvents.Web.Web.Infrastructure.Http;

/// <summary>
/// Registers all typed HTTP clients used by the Blazor frontend.
/// Call <c>builder.Services.AddBeepHttpClients()</c> from Program.cs.
/// </summary>
public static class HttpClientRegistrationExtensions
{
    /// <summary>
    /// Registers <see cref="StreamingAdminHttpClient"/> as the primary typed client
    /// targeting the Aspire-resolved "apiservice" address, with standard resilience
    /// (retry + circuit breaker) applied via the Microsoft.Extensions.Http.Resilience
    /// handler included in ServiceDefaults.
    /// </summary>
    public static IServiceCollection AddBeepHttpClients(
        this IServiceCollection services)
    {
        services
            .AddHttpClient<IStreamingAdminClient, StreamingAdminHttpClient>(
                client => client.BaseAddress = new Uri("https+http://apiservice"))
            .AddStandardResilienceHandler(options =>
            {
                // AttemptTimeout must be ≤ half of CircuitBreaker.SamplingDuration (default 30 s).
                // 10 s × 2 = 20 s < 30 s ✓
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(10);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(60);
            });

        return services;
    }
}
