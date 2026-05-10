using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class SubscriptionEndpoints
{
    public static IEndpointRouteBuilder MapSubscriptionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Subscriptions).WithTags("Subscriptions");

        // ── List subscriptions (optionally filtered by topic) ───────────────

        group.MapGet("", async (string? topic, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ListSubscriptionsAsync(topic, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ListSubscriptions")
        .WithSummary("List all active subscriptions, optionally filtered by topic");

        // ── Get subscription detail ─────────────────────────────────────────

        group.MapGet("/{topic}/{subscriptionName}", async (string topic, string subscriptionName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetSubscriptionDetailAsync(topic, subscriptionName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetSubscriptionDetail")
        .WithSummary("Get detailed information about a subscription");

        // ── Create subscription ─────────────────────────────────────────────

        group.MapPost("", async (CreateSubscriptionViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.CreateSubscriptionAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.Subscriptions}/{vm.Topic}/{vm.SubscriptionName}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("CreateSubscription")
        .WithSummary("Create a named subscription on a topic");

        // ── Delete subscription ─────────────────────────────────────────────

        group.MapDelete("/{topic}/{subscriptionName}", async (string topic, string subscriptionName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteSubscriptionAsync(topic, subscriptionName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteSubscription")
        .WithSummary("Delete a subscription and disconnect all its consumers");

        // ── Disconnect a consumer ───────────────────────────────────────────

        group.MapPost("/{topic}/{subscriptionName}/disconnect/{consumerId}", async (
            string topic, string subscriptionName, string consumerId,
            IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DisconnectConsumerAsync(topic, subscriptionName, consumerId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DisconnectConsumer")
        .WithSummary("Forcibly disconnect a consumer from a subscription");

        return app;
    }
}
