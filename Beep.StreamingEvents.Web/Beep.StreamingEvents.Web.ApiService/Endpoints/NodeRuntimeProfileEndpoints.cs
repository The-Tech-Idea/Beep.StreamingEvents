using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class NodeRuntimeProfileEndpoints
{
    public static IEndpointRouteBuilder MapNodeRuntimeProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.NodeConfig).WithTags("NodeConfig").WithOpenApi();

        group.MapGet("/", async (
            string? configPath,
            INodeRuntimeProfileFacade facade,
            CancellationToken ct) =>
        {
            var result = await facade.LoadAsync(configPath, ct).ConfigureAwait(false);
            return ToHttpResult(result);
        })
        .WithName("GetNodeRuntimeProfile")
        .WithSummary("Load the current node runtime profile");

        group.MapPost("/", async (
            ApplyNodeRuntimeProfileApiRequest request,
            INodeRuntimeProfileFacade facade,
            CancellationToken ct) =>
        {
            var result = await facade.ApplyProfileAsync(
                new ApplyNodeRuntimeProfileRequest(
                    new NodeRuntimeProfileDefinition(
                        request.NodeId,
                        request.DisplayName,
                        request.Role,
                        request.StorageProvider,
                        request.StorageConnectionOrDataDir,
                        request.ClusterEnabled,
                        request.ClusterSeeds,
                        request.ReplicationFactor,
                        request.HttpEnabled,
                        request.HttpPort,
                        request.HealthEnabled),
                    request.OutputPath,
                    request.DryRun),
                ct).ConfigureAwait(false);

            return ToHttpResult(result, request.DryRun ? StatusCodes.Status200OK : StatusCodes.Status201Created);
        })
        .WithName("ApplyNodeRuntimeProfile")
        .WithSummary("Persist a node runtime profile to a config file");

        group.MapPut("/values/{key}", async (
            string key,
            SetNodeRuntimeConfigValueApiRequest request,
            INodeRuntimeProfileFacade facade,
            CancellationToken ct) =>
        {
            var result = await facade.SetValueAsync(
                new SetNodeRuntimeConfigValueRequest(key, request.Value, request.ConfigPath),
                ct).ConfigureAwait(false);

            return ToHttpResult(result);
        })
        .WithName("SetNodeRuntimeConfigValue")
        .WithSummary("Update or clear a single node runtime config value");

        group.MapPost("/storage/switch", async (
            SwitchNodeStorageProviderApiRequest request,
            INodeRuntimeProfileFacade facade,
            CancellationToken ct) =>
        {
            var result = await facade.SwitchStorageProviderAsync(
                new SwitchNodeStorageProviderRequest(
                    request.Provider,
                    request.Connection,
                    request.Hot,
                    request.ConfigPath),
                progress: null,
                ct).ConfigureAwait(false);

            return ToHttpResult(result);
        })
        .WithName("SwitchNodeStorageProviderConfig")
        .WithSummary("Switch the node storage provider using the shared runtime profile facade");

        return app;
    }

    private static IResult ToHttpResult(
        OperatorActionResult<NodeRuntimeProfileSnapshot> result,
        int successStatusCode = StatusCodes.Status200OK)
    {
        var payload = new NodeRuntimeProfileActionResponse(
            result.IsSuccess,
            result.IsNoOp,
            result.Summary,
            result.Detail,
            result.ErrorCategory.ToString(),
            result.Warnings,
            result.ValidationIssues,
            result.Value);

        return Results.Json(
            payload,
            statusCode: result.IsSuccess ? successStatusCode : MapStatusCode(result.ErrorCategory));
    }

    private static int MapStatusCode(OperatorErrorCategory category)
        => category switch
        {
            OperatorErrorCategory.Validation => StatusCodes.Status400BadRequest,
            OperatorErrorCategory.Conflict => StatusCodes.Status409Conflict,
            OperatorErrorCategory.NotFound => StatusCodes.Status404NotFound,
            OperatorErrorCategory.Unsupported => StatusCodes.Status501NotImplemented,
            OperatorErrorCategory.Cancelled => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status500InternalServerError,
        };

    private sealed record ApplyNodeRuntimeProfileApiRequest(
        string NodeId,
        string? DisplayName,
        string Role,
        string StorageProvider,
        string? StorageConnectionOrDataDir,
        bool ClusterEnabled,
        IReadOnlyList<string>? ClusterSeeds,
        int ReplicationFactor,
        bool HttpEnabled,
        int HttpPort,
        bool HealthEnabled,
        string OutputPath,
        bool DryRun = false);

    private sealed record SetNodeRuntimeConfigValueApiRequest(
        string? Value,
        string? ConfigPath = null);

    private sealed record SwitchNodeStorageProviderApiRequest(
        string Provider,
        string? Connection,
        bool Hot = false,
        string? ConfigPath = null);

    private sealed record NodeRuntimeProfileActionResponse(
        bool IsSuccess,
        bool IsNoOp,
        string Summary,
        string? Detail,
        string ErrorCategory,
        IReadOnlyList<string> Warnings,
        IReadOnlyList<OperatorValidationIssue> ValidationIssues,
        NodeRuntimeProfileSnapshot? Profile);
}