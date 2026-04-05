using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Store.GeoReplication;

// ── Clusters ──────────────────────────────────────────────────────────────────
public sealed record LoadClustersAction;
public sealed record LoadClustersSuccessAction(IReadOnlyList<RemoteClusterDto> Clusters);
public sealed record LoadClustersFailedAction(string Error);

public sealed record RegisterClusterAction(RegisterClusterViewModel Vm);
public sealed record RegisterClusterSuccessAction(RemoteClusterDto Cluster);
public sealed record RegisterClusterFailedAction(string Error);

public sealed record RemoveClusterAction(string ClusterId);
public sealed record RemoveClusterSuccessAction(string ClusterId);
public sealed record RemoveClusterFailedAction(string Error);

// ── Policies ──────────────────────────────────────────────────────────────────
public sealed record LoadPoliciesAction;
public sealed record LoadPoliciesSuccessAction(IReadOnlyList<ReplicationPolicyDto> Policies);
public sealed record LoadPoliciesFailedAction(string Error);

public sealed record CreatePolicyAction(CreateReplicationPolicyViewModel Vm);
public sealed record CreatePolicySuccessAction(ReplicationPolicyDto Policy);
public sealed record CreatePolicyFailedAction(string Error);

public sealed record DeletePolicyAction(string PolicyName);
public sealed record DeletePolicySuccessAction(string PolicyName);
public sealed record DeletePolicyFailedAction(string Error);

public sealed record LoadPolicyStatusAction(string PolicyName);
public sealed record LoadPolicyStatusSuccessAction(ReplicationStatusDto Status);
public sealed record LoadPolicyStatusFailedAction(string Error);

public sealed record PausePolicyAction(string PolicyName);
public sealed record ResumePolicyAction(string PolicyName);
public sealed record PolicyActionSuccessAction(string PolicyName);
public sealed record PolicyActionFailedAction(string Error);
