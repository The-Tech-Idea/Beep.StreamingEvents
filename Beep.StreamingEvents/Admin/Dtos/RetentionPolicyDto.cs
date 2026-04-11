namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

/// <summary>Structured retention policy returned by admin APIs.</summary>
public sealed record RetentionPolicyDto
{
    /// <summary>Maximum age in milliseconds. Null = no time-based retention.</summary>
    public long?  MaxAgeMs        { get; init; }
    /// <summary>Maximum total size in bytes. Null = no size limit.</summary>
    public long?  MaxSizeBytes    { get; init; }
    /// <summary>Maximum messages per partition. Null = no count limit.</summary>
    public long?  MaxMessageCount { get; init; }
    /// <summary>Cleanup mode: Delete, Compact, or Tiered.</summary>
    public string CleanupMode     { get; init; } = "Delete";
}
