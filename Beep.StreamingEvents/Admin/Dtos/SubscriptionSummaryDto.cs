namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record SubscriptionSummaryDto
{
    public string Topic            { get; init; } = string.Empty;
    public string SubscriptionName { get; init; } = string.Empty;
    public string Type             { get; init; } = string.Empty;
    public int    ConsumerCount    { get; init; }
    public string State            { get; init; } = string.Empty;
}
