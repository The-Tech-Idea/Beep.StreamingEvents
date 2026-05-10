using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class QueryEndpoints
{
    public static IEndpointRouteBuilder MapQueryEndpoints(this IEndpointRouteBuilder app)
    {
        var query = app.MapGroup(ApiRouteConstants.Query)
            .WithTags("BeepQL Query Engine");

        // ── Execute query ───────────────────────────────────────────────────

        query.MapPost("", async (ExecuteQueryViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ExecuteQueryAsync(vm.Ql, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ExecuteQuery")
        .WithSummary("Execute a BeepQL query (pull mode)");

        // ── Explain query ───────────────────────────────────────────────────

        query.MapPost("/explain", async (ExecuteQueryViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ExplainQueryAsync(vm.Ql, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ExplainQuery")
        .WithSummary("Return execution plan for a BeepQL query without running it");

        // ── List continuous queries ─────────────────────────────────────────

        query.MapGet("/continuous", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ListContinuousQueriesAsync(ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ListContinuousQueries")
        .WithSummary("List all active continuous queries (streams and materialized views)");

        // ── Drop continuous query ───────────────────────────────────────────

        query.MapDelete("/continuous/{name}", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DropContinuousQueryAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DropContinuousQuery")
        .WithSummary("Drop a continuous query (stream or materialized view) by name");

        return app;
    }
}
