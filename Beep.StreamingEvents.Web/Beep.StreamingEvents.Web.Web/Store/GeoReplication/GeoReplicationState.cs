using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.GeoReplication;

[FeatureState]
public sealed record GeoReplicationState
{
    public bool                                   IsLoading  { get; init; }
    public bool                                   IsCreating { get; init; }
    public string?                                Error      { get; init; }
    public IReadOnlyList<RemoteClusterDto>?       Clusters   { get; init; }
    public IReadOnlyList<ReplicationPolicyDto>?   Policies   { get; init; }
    public ReplicationStatusDto?                  SelectedPolicyStatus { get; init; }
}
