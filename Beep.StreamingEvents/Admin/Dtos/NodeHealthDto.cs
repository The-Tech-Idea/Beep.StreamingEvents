using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record NodeHealthDto
{
    public string   NodeId               { get; init; } = string.Empty;
    public string   Status               { get; init; } = string.Empty;
    public DateTime Timestamp            { get; init; }
    public TimeSpan Uptime               { get; init; }
    public int      TopicCount           { get; init; }
    public long     TotalMessagesIn      { get; init; }
    public long     TotalMessagesOut     { get; init; }
    public long     PendingMessages      { get; init; }
    public long     StoredBytes          { get; init; }
    public int      ActiveConsumerGroups { get; init; }
    public string?  ErrorMessage         { get; init; }
    public long     IngressBytes         { get; init; }
    public long     EgressBytes          { get; init; }
    public long     DiskCapacityBytes    { get; init; }
    public long     DiskFreeBytes        { get; init; }
}
