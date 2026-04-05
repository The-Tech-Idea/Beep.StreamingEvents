using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.KeyValue;

// ── Enums ─────────────────────────────────────────────────────────────────────

/// <summary>Type of operation recorded against a key.</summary>
public enum KvOperation
{
    Put,
    Delete,
    Purge
}

// ── Core models ───────────────────────────────────────────────────────────────

/// <summary>A single versioned entry within a KV bucket.</summary>
public sealed class KvEntry<TValue>
{
    /// <summary>The logical key.</summary>
    public string Key { get; init; }

    /// <summary>Deserialized value. <c>default</c> for Delete/Purge operations.</summary>
    public TValue Value { get; init; }

    /// <summary>Monotonically increasing revision number for this key.</summary>
    public long Revision { get; init; }

    /// <summary>Timestamp when this revision was created.</summary>
    public DateTimeOffset Created { get; init; }

    /// <summary>Type of mutation that created this entry.</summary>
    public KvOperation Operation { get; init; }
}

// ── Configuration ─────────────────────────────────────────────────────────────

/// <summary>Configuration for a KV bucket backed by a compacted topic.</summary>
public sealed class KvBucketConfig
{
    /// <summary>Bucket name. Maps to compacted topic <c>__kv_{BucketName}</c>.</summary>
    public string BucketName { get; set; }

    /// <summary>Number of historical revisions to retain per key. 1 = no history.</summary>
    public int MaxHistoryPerKey { get; set; } = 1;

    /// <summary>Optional TTL for entries. <c>null</c> = no expiry.</summary>
    public TimeSpan? TTL { get; set; }

    /// <summary>Maximum total bucket size in bytes. <c>null</c> = unlimited.</summary>
    public long? MaxBucketSizeBytes { get; set; }

    /// <summary>Maximum number of keys. <c>null</c> = unlimited.</summary>
    public int? MaxKeys { get; set; }
}

// ── Status ────────────────────────────────────────────────────────────────────

/// <summary>Point-in-time status of a KV bucket.</summary>
public sealed class KvBucketStatus
{
    public string BucketName { get; init; }
    public long KeyCount { get; init; }
    public long TotalRevisions { get; init; }
    public long SizeBytes { get; init; }
}
