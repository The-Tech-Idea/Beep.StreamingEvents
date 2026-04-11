using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record SubscriptionConsumerDto
{
    public string   ConsumerId  { get; init; } = string.Empty;
    public string   Role        { get; init; } = string.Empty;
    public DateTime JoinedAt    { get; init; }
    public int      BucketCount { get; init; }
}
