namespace Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

/// <summary>Per-topic/partition lag snapshot inside a consumer lag push update.</summary>
public sealed record TopicPartitionLag(string Topic, int Partition, long Lag, long CurrentOffset, long EndOffset);

/// <summary>Push payload for a consumer group lag update.</summary>
public sealed record ConsumerLagUpdateViewModel
{
    public required string                       GroupId   { get; init; }
    public required IReadOnlyList<TopicPartitionLag> Lags { get; init; }
    public          DateTimeOffset               At        { get; init; } = DateTimeOffset.UtcNow;

    public long TotalLag => Lags.Sum(l => l.Lag);
}
