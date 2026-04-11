using System;
using System.Collections.Generic;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class ClusterMetadataStore
    {
        public void UpdateNodeRuntimeStatus(string nodeId, NodeStatus status)
        {
            if (_nodes.TryGetValue(nodeId, out var reg))
            {
                reg.RuntimeStatus = status;
                BumpVersion($"Node {nodeId} runtime status -> {status}");
            }
        }

        public void UpdateNodeMembershipState(
            string nodeId,
            NodeMembershipState membershipState,
            long? expectedIncarnation = null)
        {
            if (!_nodes.TryGetValue(nodeId, out var reg))
                return;

            EnsureMatchingIncarnation(reg, expectedIncarnation);
            reg.MembershipState = membershipState;
            BumpVersion($"Node {nodeId} membership -> {membershipState}");
        }

        public void MarkNodeFaulted(string nodeId, long? expectedIncarnation = null)
        {
            if (!_nodes.TryGetValue(nodeId, out var reg))
                return;

            EnsureMatchingIncarnation(reg, expectedIncarnation);
            reg.MembershipState = NodeMembershipState.Faulted;
            reg.RuntimeStatus = NodeStatus.Faulted;
            BumpVersion($"Node {nodeId} faulted (incarnation {reg.Incarnation})");
        }

        public void UpdateNodeHeartbeat(string nodeId, long expectedIncarnation, DateTime timestamp)
        {
            if (_nodes.TryGetValue(nodeId, out var reg))
            {
                EnsureMatchingIncarnation(reg, expectedIncarnation);
                reg.LastHeartbeat = timestamp;

                if (reg.MembershipState == NodeMembershipState.Joining)
                {
                    reg.MembershipState = NodeMembershipState.Active;
                    BumpVersion($"Node {nodeId} membership -> Active");
                }
            }
        }

        public IReadOnlyList<NodeRegistration> GetAvailableBrokerNodes()
            => _nodes.Values
                .Where(n =>
                    (n.Role == NodeRole.Broker || n.Role == NodeRole.ControllerBroker)
                    && n.CanServeAssignments)
                .ToList();

        private static void PrepareRegistration(NodeRegistration registration, NodeRegistration? existing)
        {
            if (registration.Incarnation <= 0)
            {
                registration.Incarnation = existing is null ? 1 : existing.Incarnation + 1;
            }
            else if (existing is not null && registration.Incarnation <= existing.Incarnation)
            {
                throw new InvalidOperationException(
                    $"Stale registration for node '{registration.NodeId}'. Expected an incarnation greater than {existing.Incarnation}, but got {registration.Incarnation}.");
            }

            if (registration.MembershipState == NodeMembershipState.Provisioned)
            {
                registration.MembershipState = NodeMembershipState.Joining;
            }
        }

        private static void EnsureMatchingIncarnation(NodeRegistration registration, long? expectedIncarnation)
        {
            if (expectedIncarnation.HasValue && registration.Incarnation != expectedIncarnation.Value)
            {
                throw new InvalidOperationException(
                    $"Stale node operation for '{registration.NodeId}'. Expected incarnation {registration.Incarnation}, but received {expectedIncarnation.Value}.");
            }
        }
    }
}