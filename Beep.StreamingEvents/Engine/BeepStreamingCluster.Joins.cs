using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class BeepStreamingCluster
    {
        /// <summary>
        /// Accepts or rejects an orphan node join request using the cluster controller as the
        /// sole live-membership authority.
        /// </summary>
        /// <param name="spec">The joining node's advertised identity and endpoint.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>
        /// A <see cref="NodeJoinAcceptance"/> containing the accepted incarnation when the
        /// controller admits the node, or a rejection payload when the request is invalid or
        /// no active controller is available.
        /// </returns>
        public async Task<NodeJoinAcceptance> AcceptOrphanJoinAsync(
            NodeSpec spec,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(spec);

            var clusterId = string.IsNullOrWhiteSpace(spec.ClusterId) ? ClusterId : spec.ClusterId;
            var endpoint = spec.AdvertisedEndpoint;

            if (!string.Equals(clusterId, ClusterId, StringComparison.Ordinal))
            {
                return RejectJoin(spec, clusterId, $"Node targets cluster '{clusterId}', but this cluster is '{ClusterId}'.");
            }

            if (string.IsNullOrWhiteSpace(endpoint))
            {
                return RejectJoin(spec, clusterId, "Node must advertise an admin endpoint before joining the cluster.");
            }

            if (_controller is null || !_controller.IsActiveController)
            {
                return RejectJoin(spec, clusterId, "No active controller is available to accept live membership.");
            }

            var registration = new NodeRegistration
            {
                NodeId = spec.NodeId,
                ClusterId = clusterId,
                Role = spec.RoleKind,
                Endpoint = endpoint,
                RuntimeStatus = NodeStatus.Running,
                MembershipState = NodeMembershipState.Joining,
                LastHeartbeat = DateTime.UtcNow,
            };

            try
            {
                await _controller.RegisterNodeAsync(registration, cancellationToken).ConfigureAwait(false);

                return new NodeJoinAcceptance
                {
                    Accepted = true,
                    NodeId = registration.NodeId,
                    ClusterId = registration.ClusterId,
                    Role = registration.Role.ToString(),
                    MembershipState = registration.MembershipState.ToString(),
                    Incarnation = registration.Incarnation,
                    LeaderNodeId = _controller.InstanceId,
                };
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                return RejectJoin(spec, clusterId, ex.Message);
            }
        }

        private static NodeJoinAcceptance RejectJoin(NodeSpec spec, string? clusterId, string error)
            => new()
            {
                Accepted = false,
                NodeId = spec.NodeId,
                ClusterId = clusterId,
                Role = spec.Role,
                Error = error,
            };
    }
}