using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class ClusterController
    {
        public Task RegisterNodeAsync(NodeRegistration registration, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(registration);

            Metadata.RegisterNode(registration);
            Metadata.UpdateNodeMembershipState(
                registration.NodeId,
                NodeMembershipState.Active,
                registration.Incarnation);
            Metadata.UpdateNodeHeartbeat(
                registration.NodeId,
                registration.Incarnation,
                DateTime.UtcNow);

            return Task.CompletedTask;
        }

        public Task HeartbeatAsync(string nodeId, CancellationToken cancellationToken = default)
        {
            Metadata.UpdateNodeHeartbeat(nodeId, DateTime.UtcNow);
            return Task.CompletedTask;
        }

        public Task HeartbeatAsync(string nodeId, long incarnation, CancellationToken cancellationToken = default)
        {
            Metadata.UpdateNodeHeartbeat(nodeId, incarnation, DateTime.UtcNow);
            return Task.CompletedTask;
        }
    }
}