using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class FunctionEndpoints
{
    public static IEndpointRouteBuilder MapFunctionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Functions).WithTags("Functions");

        // ── List all deployed functions ─────────────────────────────────────

        group.MapGet("", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ListFunctionsAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ListFunctions")
        .WithSummary("List all deployed stream processing functions");

        // ── Get function status ─────────────────────────────────────────────

        group.MapGet("/{name}", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetFunctionStatusAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetFunctionStatus")
        .WithSummary("Get status and details of a function");

        // ── Deploy a new function ───────────────────────────────────────────

        group.MapPost("", async (DeployFunctionViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeployFunctionAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.Functions}/{vm.Name}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeployFunction")
        .WithSummary("Deploy a new stream processing function");

        // ── Start a function ────────────────────────────────────────────────

        group.MapPost("/{name}/start", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.StartFunctionAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("StartFunction")
        .WithSummary("Start consuming and processing for a function");

        // ── Stop a function ─────────────────────────────────────────────────

        group.MapPost("/{name}/stop", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.StopFunctionAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("StopFunction")
        .WithSummary("Stop a running function");

        // ── Pause a function ────────────────────────────────────────────────

        group.MapPost("/{name}/pause", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.PauseFunctionAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("PauseFunction")
        .WithSummary("Pause a running function (preserves state)");

        // ── Resume a function ───────────────────────────────────────────────

        group.MapPost("/{name}/resume", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ResumeFunctionAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ResumeFunction")
        .WithSummary("Resume a paused function");

        // ── Delete a function ───────────────────────────────────────────────

        group.MapDelete("/{name}", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteFunctionAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteFunction")
        .WithSummary("Stop and remove a function");

        return app;
    }
}
