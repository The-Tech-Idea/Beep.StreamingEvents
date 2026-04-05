using System;

namespace TheTechIdea.Beep.StreamandEvents.Models;

/// <summary>
/// High-level retention policy that maps to <see cref="TopicStorageConfig"/> retention fields.
/// Use this from admin APIs and CLI; the storage layer reads <c>TopicStorageConfig</c> directly.
/// </summary>
public sealed class RetentionPolicy
{
    /// <summary>Delete messages older than this duration. Null = no time-based retention.</summary>
    public TimeSpan? MaxAge { get; set; }

    /// <summary>Maximum total size in bytes across all partitions. Null = no size limit.</summary>
    public long? MaxSizeBytes { get; set; }

    /// <summary>Maximum messages to keep per partition. Null = no count limit.</summary>
    public long? MaxMessageCount { get; set; }

    /// <summary>How expired data is handled.</summary>
    public RetentionCleanupMode CleanupMode { get; set; } = RetentionCleanupMode.Delete;

    /// <summary>Returns true when at least one retention constraint is set.</summary>
    public bool IsConfigured => MaxAge.HasValue || MaxSizeBytes.HasValue || MaxMessageCount.HasValue;

    // ── Mapping helpers ──────────────────────────────────────────────────

    /// <summary>Applies this policy onto a <see cref="TopicStorageConfig"/>.</summary>
    public TopicStorageConfig ApplyTo(TopicStorageConfig existing) => new()
    {
        RetentionPeriod  = MaxAge ?? existing.RetentionPeriod,
        MaxSizeBytes     = MaxSizeBytes ?? existing.MaxSizeBytes,
        MaxMessageCount  = MaxMessageCount ?? existing.MaxMessageCount,
        IsCompacted      = existing.IsCompacted,
        ReplicationFactor = existing.ReplicationFactor,
        CleanupMode      = CleanupMode,
    };

    /// <summary>Creates a <see cref="RetentionPolicy"/> from an existing <see cref="TopicStorageConfig"/>.</summary>
    public static RetentionPolicy FromConfig(TopicStorageConfig config) => new()
    {
        MaxAge          = config.RetentionPeriod,
        MaxSizeBytes    = config.MaxSizeBytes,
        MaxMessageCount = config.MaxMessageCount,
        CleanupMode     = config.CleanupMode,
    };

    // ── Presets ──────────────────────────────────────────────────────────

    /// <summary>7-day time-based retention (the default for most streaming platforms).</summary>
    public static RetentionPolicy SevenDays => new() { MaxAge = TimeSpan.FromDays(7) };

    /// <summary>Infinite retention — messages are never deleted.</summary>
    public static RetentionPolicy Infinite => new();

    /// <summary>Keep at most <paramref name="count"/> messages per partition.</summary>
    public static RetentionPolicy ByCount(long count) => new() { MaxMessageCount = count };

    /// <summary>Keep at most <paramref name="sizeBytes"/> total bytes.</summary>
    public static RetentionPolicy BySize(long sizeBytes) => new() { MaxSizeBytes = sizeBytes };
}
