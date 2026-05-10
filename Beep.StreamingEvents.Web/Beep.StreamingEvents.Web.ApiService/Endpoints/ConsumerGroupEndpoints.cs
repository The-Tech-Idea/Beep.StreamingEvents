using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class ConsumerGroupEndpoints
{
    public static IEndpointRouteBuilder MapConsumerGroupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Consumers).WithTags("ConsumerGroups");

        group.MapGet("", async (
            IStreamingAdminService service,
            int page = 1, int pageSize = 25,
            string? search = null,
            string? stateFilter = null,
            CancellationToken ct = default) =>
        {
            var result = await service.GetConsumerGroupsAsync(new PaginationRequest { Page = page, PageSize = pageSize }, ct, search, stateFilter).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetConsumerGroups")
        .WithSummary("List consumer groups");

        group.MapGet("/{groupId}", async (
            string groupId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetConsumerGroupDetailAsync(groupId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetConsumerGroupDetail")
        .WithSummary("Get consumer group detail with lag");

        group.MapGet("/{groupId}/lag", async (
            string groupId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetConsumerGroupLagDetailAsync(groupId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetConsumerGroupLagDetail")
        .WithSummary("Get owner-aligned per-partition lag detail for a consumer group");

        group.MapPost("/reset-offset", async (
            ResetOffsetViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ResetOffsetAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ResetConsumerGroupOffset")
        .WithSummary("Reset consumer group offsets");

        group.MapDelete("/{groupId}", async (
            string groupId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteConsumerGroupAsync(groupId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteConsumerGroup")
        .WithSummary("Delete a consumer group");

        return app;
    }
}
