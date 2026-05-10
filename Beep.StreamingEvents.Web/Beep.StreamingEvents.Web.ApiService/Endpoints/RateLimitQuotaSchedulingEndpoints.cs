using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class RateLimitQuotaSchedulingEndpoints
{
    public static IEndpointRouteBuilder MapRateLimitQuotaSchedulingEndpoints(this IEndpointRouteBuilder app)
    {
        var rl = app.MapGroup(ApiRouteConstants.RateLimits)
            .WithTags("Rate Limiting");

        var quotas = app.MapGroup(ApiRouteConstants.Quotas)
            .WithTags("Quotas");

        var sched = app.MapGroup(ApiRouteConstants.Scheduling)
            .WithTags("Message Scheduling");

        // ── Rate Limits ─────────────────────────────────────────────────────

        rl.MapGet("/{clientId}/{topic}", async (string clientId, string topic, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetRateLimitAsync(clientId, topic, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetRateLimit")
        .WithSummary("Get rate limit config for a client and topic");

        rl.MapPut("", async (SetRateLimitViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.SetRateLimitAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("SetRateLimit")
        .WithSummary("Set or update rate limit for a client / topic pair");

        rl.MapDelete("/{clientId}/{topic}", async (string clientId, string topic, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.RemoveRateLimitAsync(clientId, topic, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("RemoveRateLimit")
        .WithSummary("Remove rate limit config for a client and topic");

        // ── Quotas ──────────────────────────────────────────────────────────

        quotas.MapGet("/{tenantId}", async (string tenantId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetTenantQuotaAsync(tenantId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetTenantQuota")
        .WithSummary("Get quota configuration for a tenant");

        quotas.MapPut("", async (SetTenantQuotaViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.SetTenantQuotaAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("SetTenantQuota")
        .WithSummary("Set or update quota limits for a tenant");

        quotas.MapGet("/{tenantId}/usage", async (string tenantId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetTenantUsageAsync(tenantId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetTenantUsage")
        .WithSummary("Get real-time usage snapshot for a tenant against its quotas");

        // ── Scheduling ──────────────────────────────────────────────────────

        sched.MapGet("/{topic}", async (string topic, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ListScheduledMessagesAsync(topic, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ListScheduledMessages")
        .WithSummary("List pending scheduled messages for a topic");

        sched.MapDelete("/{scheduleId}", async (string scheduleId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.CancelScheduledMessageAsync(scheduleId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("CancelScheduledMessage")
        .WithSummary("Cancel a pending scheduled message before delivery");

        return app;
    }
}
