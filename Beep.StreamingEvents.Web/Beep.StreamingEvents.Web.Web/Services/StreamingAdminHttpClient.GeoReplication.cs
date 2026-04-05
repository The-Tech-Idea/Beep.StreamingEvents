using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    // ── Clusters ────────────────────────────────────────────────────────────

    public Task<OperationResult<IReadOnlyList<RemoteClusterDto>>> ListRemoteClustersAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<RemoteClusterDto>>("/api/v1/geo-replication/clusters", ct);

    public Task<OperationResult<RemoteClusterDto>> RegisterClusterAsync(RegisterClusterViewModel vm, CancellationToken ct = default)
        => PostAsync<RegisterClusterViewModel, RemoteClusterDto>("/api/v1/geo-replication/clusters", vm, ct);

    public Task<OperationResult<bool>> RemoveClusterAsync(string clusterId, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/geo-replication/clusters/{Uri.EscapeDataString(clusterId)}", ct);

    // ── Policies ────────────────────────────────────────────────────────────

    public Task<OperationResult<IReadOnlyList<ReplicationPolicyDto>>> ListReplicationPoliciesAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<ReplicationPolicyDto>>("/api/v1/geo-replication/policies", ct);

    public Task<OperationResult<ReplicationPolicyDto>> CreateReplicationPolicyAsync(CreateReplicationPolicyViewModel vm, CancellationToken ct = default)
        => PostAsync<CreateReplicationPolicyViewModel, ReplicationPolicyDto>("/api/v1/geo-replication/policies", vm, ct);

    public Task<OperationResult<bool>> DeleteReplicationPolicyAsync(string policyName, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/geo-replication/policies/{Uri.EscapeDataString(policyName)}", ct);

    public Task<OperationResult<ReplicationStatusDto>> GetReplicationStatusAsync(string policyName, CancellationToken ct = default)
        => GetAsync<ReplicationStatusDto>($"/api/v1/geo-replication/policies/{Uri.EscapeDataString(policyName)}/status", ct);

    public Task<OperationResult<bool>> PauseReplicationAsync(string policyName, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/geo-replication/policies/{Uri.EscapeDataString(policyName)}/pause", new { }, ct);

    public Task<OperationResult<bool>> ResumeReplicationAsync(string policyName, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/geo-replication/policies/{Uri.EscapeDataString(policyName)}/resume", new { }, ct);
}
