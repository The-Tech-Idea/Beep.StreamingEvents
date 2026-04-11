namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class BeepStreamingNode
    {
        public string? ClusterId { get; internal set; }

        public NodeMembershipState MembershipState { get; internal set; } = NodeMembershipState.Provisioned;

        public long Incarnation { get; internal set; }

        internal void ApplyMembership(NodeRegistration registration)
        {
            ClusterId = registration.ClusterId ?? ClusterId;
            MembershipState = registration.MembershipState;
            Incarnation = registration.Incarnation;
        }
    }
}