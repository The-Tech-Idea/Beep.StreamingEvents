using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Constants;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    private static string ClusterRoute => $"/{ApiRouteConstants.Cluster}";

    public Task<OperationResult<ClusterSummaryDto>> GetClusterSummaryAsync(CancellationToken ct = default)
        => GetAsync<ClusterSummaryDto>(ClusterRoute, ct);

    public Task<OperationResult<ClusterConfigDto>> GetClusterConfigAsync(CancellationToken ct = default)
        => GetAsync<ClusterConfigDto>($"{ClusterRoute}/config", ct);

    public Task<OperationResult<ClusterConfigDto>> UpdateClusterConfigAsync(ClusterConfigUpdateDto config, CancellationToken ct = default)
        => PutAsync<ClusterConfigUpdateDto, ClusterConfigDto>($"{ClusterRoute}/config", config, ct);

    public Task<OperationResult<IReadOnlyList<NodeSummaryDto>>> GetNodesAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<NodeSummaryDto>>($"{ClusterRoute}/nodes", ct);

    public Task<OperationResult<IReadOnlyList<NodeHealthDto>>> GetNodeHealthAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<NodeHealthDto>>($"{ClusterRoute}/nodes/health", ct);

    public Task<OperationResult<NodeDiscoveryResult>> DiscoverNodesAsync(NodeDiscoveryRequest request, CancellationToken ct = default)
        => PostAsync<NodeDiscoveryRequest, NodeDiscoveryResult>($"{ClusterRoute}/nodes/discover", request, ct);

    public Task<OperationResult<NodeAdminResult>> AdminRegisterNodeAsync(NodeSpec spec, CancellationToken ct = default)
        => PostAsync<NodeSpec, NodeAdminResult>($"{ClusterRoute}/nodes", spec, ct);

    public Task<OperationResult<NodeAdminResult>> AdminUpdateNodeAsync(string nodeId, NodeSpec spec, CancellationToken ct = default)
        => PutAsync<NodeSpec, NodeAdminResult>($"{ClusterRoute}/nodes/{Uri.EscapeDataString(nodeId)}", spec, ct);

    public Task<OperationResult<bool>> AdminRemoveNodeAsync(string nodeId, CancellationToken ct = default)
        => DeleteAsync($"{ClusterRoute}/nodes/{Uri.EscapeDataString(nodeId)}", ct);

    public Task<OperationResult<NodeAdminResult>> AdminDecommissionLiveNodeAsync(string nodeId, CancellationToken ct = default)
        => PostAsync<object, NodeAdminResult>($"{ClusterRoute}/nodes/{Uri.EscapeDataString(nodeId)}/live/decommission", new { }, ct);

    public Task<OperationResult<NodeAdminResult>> AdminRestartLiveNodeAsync(string nodeId, CancellationToken ct = default)
        => PostAsync<object, NodeAdminResult>($"{ClusterRoute}/nodes/{Uri.EscapeDataString(nodeId)}/live/restart", new { }, ct);

    public Task<OperationResult<NodeAdminResult>> AdminReassignNodePartitionsAsync(string nodeId, CancellationToken ct = default)
        => PostAsync<object, NodeAdminResult>($"{ClusterRoute}/nodes/{Uri.EscapeDataString(nodeId)}/live/reassign-partitions", new { }, ct);

    public Task<OperationResult<NodeAdminResult>> AdminSetNodeRoleAsync(string nodeId, string role, CancellationToken ct = default)
        => PatchAsync<object, NodeAdminResult>($"{ClusterRoute}/nodes/{Uri.EscapeDataString(nodeId)}/role",
                                               new { Role = role }, ct);

    public Task<OperationResult<NodeAdminResult>> AdminSetNodeStorageAsync(string nodeId, string provider, IReadOnlyDictionary<string, string> storageConfig, CancellationToken ct = default)
        => PatchAsync<object, NodeAdminResult>($"{ClusterRoute}/nodes/{Uri.EscapeDataString(nodeId)}/storage",
                                               new { Provider = provider, StorageConfig = storageConfig }, ct);

    public Task<OperationResult<NodeAdminResult>> AdminAssignNodeToClusterAsync(string nodeId, IReadOnlyList<string> seeds, int replicationFactor = 1, CancellationToken ct = default)
        => PatchAsync<object, NodeAdminResult>($"{ClusterRoute}/nodes/{Uri.EscapeDataString(nodeId)}/cluster",
                                               new { Seeds = seeds, ReplicationFactor = replicationFactor }, ct);

    public Task<OperationResult<NodeAdminResult>> AdminRemoveNodeFromClusterAsync(string nodeId, CancellationToken ct = default)
        => DeleteAsync<NodeAdminResult>($"{ClusterRoute}/nodes/{Uri.EscapeDataString(nodeId)}/cluster", ct);

    public Task<OperationResult<BeepStreamConfigFile?>> AdminGetNodeConfigAsync(string nodeId, CancellationToken ct = default)
        => GetAsync<BeepStreamConfigFile?>($"{ClusterRoute}/nodes/{Uri.EscapeDataString(nodeId)}/config", ct);

    public Task<OperationResult<NodeAdminResult>> AdminSaveNodeConfigAsync(string nodeId, BeepStreamConfigFile config, CancellationToken ct = default)
        => PutAsync<BeepStreamConfigFile, NodeAdminResult>($"{ClusterRoute}/nodes/{Uri.EscapeDataString(nodeId)}/config", config, ct);

    public Task<OperationResult<int>> SeedTopicsAsync(IReadOnlyList<string> topics, int partitionCount = 1, CancellationToken ct = default)
        => PostAsync<object, int>($"{ClusterRoute}/topics/seed",
                                  new { Topics = topics, PartitionCount = partitionCount }, ct);
}
