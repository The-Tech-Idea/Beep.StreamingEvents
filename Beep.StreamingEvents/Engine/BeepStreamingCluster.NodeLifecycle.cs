using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class BeepStreamingCluster
    {
        /// <summary>
        /// Gracefully restarts a node while preserving its stable identity and requiring the
        /// controller to assign a new incarnation to the replacement runtime.
        /// </summary>
        /// <param name="nodeId">Stable node identifier to restart.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The restarted node instance.</returns>
        public async Task<IBeepStreamNode> RestartNodeAsync(
            string nodeId,
            CancellationToken cancellationToken = default)
        {
            if (!_nodes.TryGetValue(nodeId, out var node))
                throw new InvalidOperationException($"Node '{nodeId}' not found in cluster.");

            var config = node.Config ?? new BeepStreamNodeConfig
            {
                NodeId = node.NodeId,
                Role = node.Role,
            };

            await DrainAndStopNodeAsync(node, permanentLeave: false, cancellationToken).ConfigureAwait(false);

            node.StatusChanged -= OnNodeStatusChanged;
            _nodes.TryRemove(nodeId, out _);
            await node.DisposeAsync().ConfigureAwait(false);

            var restarted = await AddNodeInternalAsync(config, isStartup: false, cancellationToken).ConfigureAwait(false);

            ApplyPartitionAssignmentsToNodes();
            StopReplicationForNode(restarted.NodeId);
            StartReplicationForNode(restarted);

            if (IsBrokerNode(restarted))
            {
                StopGroupCoordinatorOnNode(restarted.NodeId);
                await StartGroupCoordinatorOnNode(restarted, cancellationToken).ConfigureAwait(false);
            }

            UpdateClusterStatus();

            TopologyChanged?.Invoke(this, new ClusterTopologyChangedEventArgs
            {
                ClusterId = ClusterId,
                Reason = $"Node {restarted.NodeId} restarted gracefully",
                AddedNodeIds = new[] { restarted.NodeId }
            });

            return restarted;
        }

        private async Task DrainAndStopNodeAsync(
            BeepStreamingNode node,
            bool permanentLeave,
            CancellationToken cancellationToken)
        {
            await TransitionNodeToDrainingAsync(node, cancellationToken).ConfigureAwait(false);

            StopReplicationForNode(node.NodeId);
            StopGroupCoordinatorOnNode(node.NodeId);
            await StopNodeHeartbeatAsync(node.NodeId).ConfigureAwait(false);

            await node.StopAsync(cancellationToken).ConfigureAwait(false);
            await TransitionNodeToStoppedAsync(node, cancellationToken).ConfigureAwait(false);

            if (permanentLeave)
            {
                await TransitionNodeToRemovedAsync(node, cancellationToken).ConfigureAwait(false);
            }
        }

        private Task TransitionNodeToDrainingAsync(BeepStreamingNode node, CancellationToken cancellationToken)
        {
            node.MembershipState = NodeMembershipState.Draining;

            if (_controller != null)
                return _controller.DrainNodeAsync(node.NodeId, node.Incarnation, cancellationToken);

            _metadata.UpdateNodeMembershipState(node.NodeId, NodeMembershipState.Draining, node.Incarnation);
            return Task.CompletedTask;
        }

        private Task TransitionNodeToStoppedAsync(BeepStreamingNode node, CancellationToken cancellationToken)
        {
            node.MembershipState = NodeMembershipState.Stopped;

            if (_controller != null)
                return _controller.StopNodeAsync(node.NodeId, node.Incarnation, cancellationToken);

            _metadata.UpdateNodeRuntimeStatus(node.NodeId, NodeStatus.Stopped);
            _metadata.UpdateNodeMembershipState(node.NodeId, NodeMembershipState.Stopped, node.Incarnation);
            return Task.CompletedTask;
        }

        private Task TransitionNodeToRemovedAsync(BeepStreamingNode node, CancellationToken cancellationToken)
        {
            node.MembershipState = NodeMembershipState.Removed;

            if (_controller != null)
                return _controller.RemoveNodeAsync(node.NodeId, node.Incarnation, cancellationToken);

            _metadata.UpdateNodeMembershipState(node.NodeId, NodeMembershipState.Removed, node.Incarnation);
            _metadata.DeregisterNode(node.NodeId);
            _metadata.RemoveNodeFromAssignments(node.NodeId);
            _metadata.ReassignGroupsFromNode(node.NodeId);
            return Task.CompletedTask;
        }

        private async Task StopNodesForClusterShutdownAsync(CancellationToken cancellationToken)
        {
            foreach (var node in _nodes.Values)
            {
                await node.StopAsync(cancellationToken).ConfigureAwait(false);
                await TransitionNodeToStoppedAsync(node, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}