using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class GeoReplicationEndpoints
{
    public static IEndpointRouteBuilder MapGeoReplicationEndpoints(this IEndpointRouteBuilder app)
    {
        var clusters = app.MapGroup(ApiRouteConstants.GeoReplication + "/clusters")
            .WithTags("GeoReplication - Clusters");

        var policies = app.MapGroup(ApiRouteConstants.GeoReplication + "/policies")
            .WithTags("GeoReplication - Policies");

        // ── Clusters ────────────────────────────────────────────────────────

        clusters.MapGet("", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ListRemoteClustersAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ListRemoteClusters")
        .WithSummary("List all registered remote clusters and their health state");

        clusters.MapPost("", async (RegisterClusterViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.RegisterClusterAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.GeoReplication}/clusters/{vm.ClusterId}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("RegisterCluster")
        .WithSummary("Register a remote cluster for geo-replication");

        clusters.MapDelete("/{clusterId}", async (string clusterId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.RemoveClusterAsync(clusterId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("RemoveCluster")
        .WithSummary("Remove a remote cluster from the registry");

        // ── Replication Policies ────────────────────────────────────────────

        policies.MapGet("", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ListReplicationPoliciesAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ListReplicationPolicies")
        .WithSummary("List all configured replication policies");

        policies.MapPost("", async (CreateReplicationPolicyViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.CreateReplicationPolicyAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.GeoReplication}/policies/{vm.PolicyName}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("CreateReplicationPolicy")
        .WithSummary("Create a new cross-cluster replication policy");

        policies.MapDelete("/{policyName}", async (string policyName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteReplicationPolicyAsync(policyName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteReplicationPolicy")
        .WithSummary("Delete a replication policy and stop its replication loop");

        // ── Status & Control ────────────────────────────────────────────────

        policies.MapGet("/{policyName}/status", async (string policyName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetReplicationStatusAsync(policyName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetReplicationStatus")
        .WithSummary("Get replication metrics for a policy (throughput, errors, lag)");

        policies.MapPost("/{policyName}/pause", async (string policyName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.PauseReplicationAsync(policyName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("PauseReplication")
        .WithSummary("Pause an active replication policy");

        policies.MapPost("/{policyName}/resume", async (string policyName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ResumeReplicationAsync(policyName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ResumeReplication")
        .WithSummary("Resume a paused replication policy");

        policies.MapPost("/{policyName}/failover", async (string policyName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.TriggerFailoverAsync(policyName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("TriggerFailover")
        .WithSummary("Manually trigger failover: promote the mirror to primary");

        return app;
    }
}
