using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Cluster;

[FeatureState]
public sealed record ClusterState
{
    public bool               IsLoading          { get; init; } = false;
    public bool               IsWorking          { get; init; } = false;
    public string?            Error              { get; init; }
    public string?            WorkError          { get; init; }
    public ClusterSummaryDto? Summary            { get; init; }
    public IReadOnlyList<NodeSummaryDto>      Nodes           { get; init; } = [];
    public IReadOnlyList<NodeStatusViewModel> LiveNodeStatuses { get; init; } = [];
}
