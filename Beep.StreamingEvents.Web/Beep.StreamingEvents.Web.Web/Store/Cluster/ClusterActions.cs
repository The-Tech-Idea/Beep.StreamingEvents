using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Store.Cluster;

// ── Summary load ──────────────────────────────────────────────────────────────
public sealed record LoadClusterAction;
public sealed record LoadClusterSuccessAction(ClusterSummaryDto Summary);
public sealed record LoadClusterFailedAction(string Error);

// ── Node list ─────────────────────────────────────────────────────────────────
public sealed record LoadNodesAction;
public sealed record LoadNodesSuccessAction(IReadOnlyList<NodeSummaryDto> Nodes);
public sealed record LoadNodesFailedAction(string Error);

// ── Register node ─────────────────────────────────────────────────────────────
public sealed record RegisterNodeAction(NodeSpec Spec);
public sealed record RegisterNodeSuccessAction;
public sealed record RegisterNodeFailedAction(string Error);

// ── Remove node ───────────────────────────────────────────────────────────────
public sealed record RemoveNodeAction(string NodeId);
public sealed record RemoveNodeSuccessAction(string NodeId);
public sealed record RemoveNodeFailedAction(string Error);

// ── Set node role ─────────────────────────────────────────────────────────────
public sealed record SetNodeRoleAction(string NodeId, string Role);
public sealed record SetNodeRoleSuccessAction(string NodeId, string Role);
public sealed record SetNodeRoleFailedAction(string Error);

// ── SignalR push actions ──────────────────────────────────────────────────────
public sealed record PushNodeStatusAction(NodeStatusViewModel Status);

// ── UI helpers ────────────────────────────────────────────────────────────────
public sealed record ClearClusterWorkErrorAction;
