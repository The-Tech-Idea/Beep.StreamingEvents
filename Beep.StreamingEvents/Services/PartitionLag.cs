namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>One partition's lag snapshot.</summary>
public sealed record PartitionLag(
    string TopicName,
    int    Partition,
    long   Hwm,
    long   Committed,
    long   Lag);
