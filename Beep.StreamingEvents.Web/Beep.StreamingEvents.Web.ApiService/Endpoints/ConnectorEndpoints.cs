using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class ConnectorEndpoints
{
    public static IEndpointRouteBuilder MapConnectorEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Connectors).WithTags("Connectors");

        // ── List all deployed connectors ────────────────────────────────────

        group.MapGet("", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ListConnectorsAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ListConnectors")
        .WithSummary("List all deployed connectors");

        // ── Get connector status ────────────────────────────────────────────

        group.MapGet("/{name}", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetConnectorStatusAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetConnectorStatus")
        .WithSummary("Get status and details of a connector");

        // ── Deploy a new connector ──────────────────────────────────────────

        group.MapPost("", async (CreateConnectorViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.CreateConnectorAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.Connectors}/{vm.ConnectorName}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("CreateConnector")
        .WithSummary("Deploy a new connector");

        // ── Delete a connector ──────────────────────────────────────────────

        group.MapDelete("/{name}", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteConnectorAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteConnector")
        .WithSummary("Stop and remove a connector");

        // ── Pause a connector ───────────────────────────────────────────────

        group.MapPost("/{name}/pause", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.PauseConnectorAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("PauseConnector")
        .WithSummary("Pause a running connector");

        // ── Resume a connector ──────────────────────────────────────────────

        group.MapPost("/{name}/resume", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ResumeConnectorAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ResumeConnector")
        .WithSummary("Resume a paused connector");

        // ── Restart a connector ─────────────────────────────────────────────

        group.MapPost("/{name}/restart", async (string name, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.RestartConnectorAsync(name, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("RestartConnector")
        .WithSummary("Restart a connector (stop then start)");

        // ── List registered connector types ─────────────────────────────────

        group.MapGet("/types", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetConnectorTypesAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetConnectorTypes")
        .WithSummary("List available connector types");

        return app;
    }
}
