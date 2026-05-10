using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class TopicEndpoints
{
    public static IEndpointRouteBuilder MapTopicEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Topics).WithTags("Topics");

        group.MapGet("", async (
            IStreamingAdminService service,
            int page = 1, int pageSize = 25, string? search = null,
            CancellationToken ct = default) =>
        {
            var result = await service.GetTopicsAsync(new PaginationRequest { Page = page, PageSize = pageSize }, search, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetTopics")
        .WithSummary("List topics with optional search");

        group.MapGet("/{name}", async (
            string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetTopicDetailAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetTopicDetail")
        .WithSummary("Get topic details");

        group.MapPost("", async (
            TopicCreateViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.CreateTopicAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.Topics}/{vm.TopicName}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("CreateTopic")
        .WithSummary("Create a new topic");

        group.MapDelete("/{name}", async (
            string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteTopicAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteTopic")
        .WithSummary("Delete a topic");

        group.MapPatch("/{name}/config", async (
            string name, Dictionary<string, string> config, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.UpdateTopicConfigAsync(name, config, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("UpdateTopicConfig")
        .WithSummary("Alter topic configuration");

        // ── Retention endpoints ─────────────────────────────────────────────

        group.MapGet("/{name}/retention", async (
            string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetTopicRetentionAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetTopicRetention")
        .WithSummary("Get the retention policy for a topic");

        group.MapPut("/{name}/retention", async (
            string name, RetentionPolicyDto policy, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.SetTopicRetentionAsync(name, policy, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("SetTopicRetention")
        .WithSummary("Update the retention policy for a topic");

        group.MapPost("/{name}/retention/trigger", async (
            string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.TriggerRetentionAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(new { triggered = true }) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("TriggerRetention")
        .WithSummary("Manually trigger retention enforcement for a topic");

        return app;
    }
}
