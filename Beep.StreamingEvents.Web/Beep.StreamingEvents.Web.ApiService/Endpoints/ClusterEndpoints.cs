using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class ClusterEndpoints
{
    public static IEndpointRouteBuilder MapClusterEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Cluster).WithTags("Cluster");

        // ── Read ──────────────────────────────────────────────────────────────

        group.MapGet("", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetClusterSummaryAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetClusterSummary")
        .WithSummary("Get cluster summary");

        group.MapGet("/config", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetClusterConfigAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetClusterConfig")
        .WithSummary("Get the editable cluster configuration projected from persisted node configs");

        group.MapPut("/config", async (ClusterConfigUpdateDto config, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.UpdateClusterConfigAsync(config, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("UpdateClusterConfig")
        .WithSummary("Persist shared cluster defaults across the node configs that back the active cluster");

        group.MapGet("/nodes", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetNodesAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetNodes")
        .WithSummary("List broker nodes");

        group.MapGet("/nodes/health", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetNodeHealthAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetNodeHealth")
        .WithSummary("List node health snapshots");

        // ── Node Administration ───────────────────────────────────────────────

        group.MapPost("/nodes", async (NodeSpec spec, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AdminRegisterNodeAsync(spec, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Created($"/cluster/nodes/{spec.NodeId}", result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("RegisterNode")
        .WithSummary("Register a new broker node");

        group.MapPost("/nodes/discover", async (NodeDiscoveryRequest request, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DiscoverNodesAsync(request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DiscoverNodes")
        .WithSummary("Probe localhost, explicit addresses, or a subnet range for nodes");

        group.MapPut("/nodes/{nodeId}", async (string nodeId, NodeSpec spec, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AdminUpdateNodeAsync(nodeId, spec, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("UpdateNode")
        .WithSummary("Update a broker node registration and config");

        group.MapDelete("/nodes/{nodeId}", async (string nodeId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AdminRemoveNodeAsync(nodeId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("RemoveNode")
        .WithSummary("Remove a node registration and config from the admin registry");

        group.MapPost("/nodes/{nodeId}/live/decommission", async (string nodeId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AdminDecommissionLiveNodeAsync(nodeId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DecommissionLiveNode")
        .WithSummary("Gracefully drain and remove a live node from the active cluster runtime");

        group.MapPost("/nodes/{nodeId}/live/restart", async (string nodeId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AdminRestartLiveNodeAsync(nodeId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("RestartLiveNode")
        .WithSummary("Gracefully restart a live node while preserving its stable identity");

        group.MapPost("/nodes/{nodeId}/live/reassign-partitions", async (string nodeId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AdminReassignNodePartitionsAsync(nodeId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ReassignNodePartitions")
        .WithSummary("Trigger a cluster-wide rebalance to refresh partition placement for the selected node");

        group.MapPatch("/nodes/{nodeId}/role", async (string nodeId, RoleUpdateRequest req, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AdminSetNodeRoleAsync(nodeId, req.Role, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("SetNodeRole")
        .WithSummary("Change the role of a node (ControllerBroker / Broker / Observer)");

        group.MapPatch("/nodes/{nodeId}/storage", async (string nodeId, NodeStorageUpdateRequest req, IStreamingAdminService service, CancellationToken ct) =>
        {
            var storageConfig = req.StorageConfig?.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase)
                                ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var result = await service.AdminSetNodeStorageAsync(nodeId, req.Provider, storageConfig, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("SetNodeStorage")
        .WithSummary("Change the storage provider and provider-specific config for a node");

        group.MapPatch("/nodes/{nodeId}/cluster", async (string nodeId, NodeClusterAssignmentRequest req, IStreamingAdminService service, CancellationToken ct) =>
        {
            var seeds = (req.Seeds ?? Array.Empty<string>())
                .Where(seed => !string.IsNullOrWhiteSpace(seed))
                .Select(seed => seed.Trim())
                .ToArray();
            var result = await service.AdminAssignNodeToClusterAsync(nodeId, seeds, req.ReplicationFactor, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("AssignNodeToCluster")
        .WithSummary("Assign a node to a cluster by writing cluster seed URLs and replication factor");

        group.MapDelete("/nodes/{nodeId}/cluster", async (string nodeId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AdminRemoveNodeFromClusterAsync(nodeId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("RemoveNodeFromCluster")
        .WithSummary("Remove a node's cluster binding without unregistering the node");

        group.MapGet("/nodes/{nodeId}/config", async (string nodeId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AdminGetNodeConfigAsync(nodeId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetNodeConfig")
        .WithSummary("Get the config file for a specific node");

        group.MapPut("/nodes/{nodeId}/config", async (string nodeId, BeepStreamConfigFile config, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AdminSaveNodeConfigAsync(nodeId, config, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("SaveNodeConfig")
        .WithSummary("Persist the canonical config file for a specific node");

        group.MapPost("/clusters", async (ClusterSpec spec, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.AdminCreateClusterAsync(spec, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("CreateCluster")
        .WithSummary("Bootstrap a new cluster with the given node specs");

        // ── Topic Seeding ─────────────────────────────────────────────────────

        group.MapPost("/topics/seed", async (SeedTopicsRequest req, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.SeedTopicsAsync(req.Topics, req.PartitionCount, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value)
                                    : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("SeedTopics")
        .WithSummary("Ensure a set of topics exist in the cluster, creating absent ones with default config");

        return app;
    }
}

/// <summary>Request body for <c>PATCH /cluster/nodes/{nodeId}/role</c>.</summary>
public sealed record RoleUpdateRequest(string Role);

/// <summary>Request body for <c>PATCH /cluster/nodes/{nodeId}/storage</c>.</summary>
public sealed class NodeStorageUpdateRequest
{
    public string Provider { get; init; } = "memory";
    public IReadOnlyDictionary<string, string> StorageConfig { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Request body for <c>PATCH /cluster/nodes/{nodeId}/cluster</c>.</summary>
public sealed class NodeClusterAssignmentRequest
{
    public IReadOnlyList<string> Seeds { get; init; } = [];
    public int ReplicationFactor { get; init; } = 1;
}

/// <summary>Request body for <c>POST /cluster/topics/seed</c>.</summary>
public sealed record SeedTopicsRequest
{
    public IReadOnlyList<string> Topics       { get; init; } = [];
    public int                   PartitionCount { get; init; } = 1;
}
