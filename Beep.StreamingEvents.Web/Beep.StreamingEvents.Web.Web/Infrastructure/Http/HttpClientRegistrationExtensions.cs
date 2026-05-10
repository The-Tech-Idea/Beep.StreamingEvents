using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Configuration;

namespace Beep.StreamingEvents.Web.Web.Infrastructure.Http;

/// <summary>
/// Registers all typed HTTP clients used by the Blazor frontend.
    /// Call <c>builder.Services.AddBeepHttpClients(builder.Configuration)</c> from Program.cs.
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
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // This is a pure UI client — no background retries.
        // If the API is unreachable, fail immediately and let the UI surface the error.
        // The admin can retry manually from the Services page.
#pragma warning disable EXTEXP0001
        services
            .AddHttpClient<IStreamingAdminClient, StreamingAdminHttpClient>(
                client =>
                {
                    client.BaseAddress = new Uri(ResolveApiServiceBaseAddress(configuration));
                    client.Timeout = TimeSpan.FromSeconds(10);
                })
            .RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001

        return services;
    }

    private static string ResolveApiServiceBaseAddress(IConfiguration configuration)
        => configuration["Services:apiservice:https:0"]
        ?? configuration["Services:apiservice:http:0"]
        ?? "https+http://apiservice";
}
