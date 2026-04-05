using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

/// <summary>
/// DLQ, Sagas, and Outbox reliability endpoints grouped under their respective prefixes.
/// </summary>
public static class ReliabilityEndpoints
{
    public static IEndpointRouteBuilder MapReliabilityEndpoints(this IEndpointRouteBuilder app)
    {
        MapDlqEndpoints(app);
        MapSagaEndpoints(app);
        MapOutboxEndpoints(app);
        return app;
    }

    private static void MapDlqEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Dlq).WithTags("DLQ").WithOpenApi();

        group.MapGet("/{dlqTopic}", async (
            string dlqTopic, IStreamingAdminService service,
            int page = 1, int pageSize = 25,
            CancellationToken ct = default) =>
        {
            var result = await service.GetDlqEntriesAsync(dlqTopic, new PaginationRequest { Page = page, PageSize = pageSize }, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetDlqEntries")
        .WithSummary("List DLQ entries for a topic");

        group.MapPost("/{dlqTopic}/replay/{entryId}", async (
            string dlqTopic, string entryId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ReplayDlqEntryAsync(dlqTopic, entryId, ct);
            return result.IsSuccess ? Results.Accepted() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ReplayDlqEntry")
        .WithSummary("Replay a single DLQ entry");

        group.MapDelete("/{dlqTopic}", async (
            string dlqTopic, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.PurgeDlqAsync(dlqTopic, ct);
            return result.IsSuccess ? Results.Ok(new { purgedCount = result.Value }) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("PurgeDlq")
        .WithSummary("Purge all entries from a DLQ topic");
    }

    private static void MapSagaEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Sagas).WithTags("Sagas").WithOpenApi();

        group.MapGet("/", async (
            IStreamingAdminService service,
            int page = 1, int pageSize = 25,
            CancellationToken ct = default) =>
        {
            var result = await service.GetSagaInstancesAsync(new PaginationRequest { Page = page, PageSize = pageSize }, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetSagaInstances")
        .WithSummary("List saga instances");

        group.MapGet("/{sagaId}", async (
            string sagaId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetSagaDetailAsync(sagaId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetSagaDetail")
        .WithSummary("Get saga instance detail");

        group.MapPost("/{sagaId}/compensate", async (
            string sagaId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.CompensateSagaAsync(sagaId, ct);
            return result.IsSuccess ? Results.Accepted() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("CompensateSaga")
        .WithSummary("Request saga compensation");
    }

    private static void MapOutboxEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Outbox).WithTags("Outbox").WithOpenApi();

        group.MapGet("/", async (
            IStreamingAdminService service,
            int page = 1, int pageSize = 25,
            CancellationToken ct = default) =>
        {
            var result = await service.GetOutboxEntriesAsync(new PaginationRequest { Page = page, PageSize = pageSize }, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetOutboxEntries")
        .WithSummary("List pending outbox entries");
    }
}
