using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class ClusterController
    {
        internal Task DrainNodeAsync(string nodeId, long incarnation, CancellationToken cancellationToken = default)
        {
            Metadata.UpdateNodeMembershipState(nodeId, NodeMembershipState.Draining, incarnation);
            return Task.CompletedTask;
        }

        internal Task StopNodeAsync(string nodeId, long incarnation, CancellationToken cancellationToken = default)
        {
            Metadata.UpdateNodeRuntimeStatus(nodeId, NodeStatus.Stopped);
            Metadata.UpdateNodeMembershipState(nodeId, NodeMembershipState.Stopped, incarnation);
            return Task.CompletedTask;
        }

        internal Task RemoveNodeAsync(string nodeId, long incarnation, CancellationToken cancellationToken = default)
        {
            Metadata.UpdateNodeMembershipState(nodeId, NodeMembershipState.Removed, incarnation);
            Metadata.DeregisterNode(nodeId);
            Metadata.RemoveNodeFromAssignments(nodeId);
            Metadata.ReassignGroupsFromNode(nodeId);
            return Task.CompletedTask;
        }
    }
}