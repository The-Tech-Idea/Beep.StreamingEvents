using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record CreateSubscriptionViewModel
{
    public string           Topic            { get; set; } = string.Empty;
    public string           SubscriptionName { get; set; } = string.Empty;
    public SubscriptionType Type             { get; set; } = SubscriptionType.Shared;
    public int              KeySharedBuckets { get; set; } = 256;
}
