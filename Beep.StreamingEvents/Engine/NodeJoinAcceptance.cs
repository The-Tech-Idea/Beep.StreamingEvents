using System;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Result returned when a leader/controller accepts or rejects a node join request.
    /// </summary>
    public sealed class NodeJoinAcceptance
    {
        public bool Accepted { get; set; }
        public string NodeId { get; set; } = string.Empty;
        public string? ClusterId { get; set; }
        public string Role { get; set; } = string.Empty;
        public string MembershipState { get; set; } = string.Empty;
        public long Incarnation { get; set; }
        public string? LeaderNodeId { get; set; }
        public string? LeaderUrl { get; set; }
        public string? Error { get; set; }

        public NodeMembershipState? MembershipStateKind
            => Enum.TryParse<NodeMembershipState>(MembershipState, ignoreCase: true, out var state)
                ? state
                : null;
    }
}