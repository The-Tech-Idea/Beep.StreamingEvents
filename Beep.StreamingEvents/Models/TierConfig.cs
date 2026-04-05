using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Models;

/// <summary>
/// Defines a single storage tier in the hot → warm → cold pipeline.
/// Each tier specifies when data should be migrated to it and where it's stored.
/// </summary>
public sealed class TierConfig
{
    /// <summary>The tier level this configuration describes.</summary>
    public TierLevel Level { get; set; }

    /// <summary>
    /// Minimum age of segments before they are migrated into this tier.
    /// For example, <c>TimeSpan.FromDays(1)</c> for warm and <c>TimeSpan.FromDays(7)</c> for cold.
    /// </summary>
    public TimeSpan AgeThreshold { get; set; }

    /// <summary>
    /// Object store provider name: <c>"filesystem"</c>, <c>"s3"</c>, <c>"azureblob"</c>, <c>"gcs"</c>.
    /// </summary>
    public string ProviderName { get; set; } = "filesystem";

    /// <summary>Connection string or endpoint for the object store provider.</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Bucket or container name for object storage providers.</summary>
    public string BucketName { get; set; } = string.Empty;

    /// <summary>Key prefix for organizing tier data within the bucket.</summary>
    public string KeyPrefix { get; set; } = string.Empty;

    /// <summary>Whether to compress segments when migrating into this tier.</summary>
    public bool CompressOnMigrate { get; set; } = true;

    /// <summary>Compression algorithm: <c>"gzip"</c>, <c>"lz4"</c>, <c>"zstd"</c>.</summary>
    public string CompressionAlgorithm { get; set; } = "gzip";

    /// <summary>Additional provider-specific configuration.</summary>
    public Dictionary<string, string> ProviderConfig { get; set; } = [];
}

/// <summary>
/// Identifies a storage tier in the tiered storage pipeline.
/// </summary>
public enum TierLevel
{
    /// <summary>Primary storage — the current <see cref="IStreamStorageProvider"/>.</summary>
    Hot = 0,

    /// <summary>Compressed local archive for medium-term retention.</summary>
    Warm = 1,

    /// <summary>Object storage (S3/Azure Blob/GCS) for long-term retention.</summary>
    Cold = 2,

    /// <summary>Deep archive — lowest cost, highest latency.</summary>
    Archive = 3,
}

/// <summary>
/// Full tiered storage configuration for a topic or the entire node.
/// </summary>
public sealed class TieredStorageConfig
{
    /// <summary>Whether tiered storage is enabled.</summary>
    public bool Enabled { get; set; }

    /// <summary>Warm tier configuration (optional).</summary>
    public TierConfig Warm { get; set; }

    /// <summary>Cold tier configuration (optional).</summary>
    public TierConfig Cold { get; set; }

    /// <summary>Archive tier configuration (optional).</summary>
    public TierConfig Archive { get; set; }

    /// <summary>Maximum concurrent segment migrations per sweep cycle.</summary>
    public int MaxConcurrentMigrations { get; set; } = 4;

    /// <summary>Interval between tier migration sweeps.</summary>
    public TimeSpan MigrationInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Whether to verify checksums after migration.</summary>
    public bool VerifyAfterMigration { get; set; } = true;

    /// <summary>Returns a disabled (no-op) configuration.</summary>
    public static TieredStorageConfig Disabled => new() { Enabled = false };
}

/// <summary>
/// Tracks the tier location and state of a storage segment.
/// </summary>
public sealed class SegmentTierInfo
{
    /// <summary>Topic name.</summary>
    public string Topic { get; set; } = string.Empty;

    /// <summary>Partition index.</summary>
    public int Partition { get; set; }

    /// <summary>Segment file name or identifier.</summary>
    public string SegmentId { get; set; } = string.Empty;

    /// <summary>Start offset of the segment.</summary>
    public long StartOffset { get; set; }

    /// <summary>End offset of the segment.</summary>
    public long EndOffset { get; set; }

    /// <summary>Original uncompressed size in bytes.</summary>
    public long OriginalSizeBytes { get; set; }

    /// <summary>Compressed/stored size in bytes (may differ from original if compressed).</summary>
    public long StoredSizeBytes { get; set; }

    /// <summary>Current tier.</summary>
    public TierLevel CurrentTier { get; set; } = TierLevel.Hot;

    /// <summary>When the segment was created.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the segment was last migrated, or null if still in the hot tier.</summary>
    public DateTimeOffset? MigratedAt { get; set; }

    /// <summary>Full object key/path in the tier's storage (bucket + key).</summary>
    public string TierLocation { get; set; } = string.Empty;

    /// <summary>Checksum (SHA-256) of the stored object for verification.</summary>
    public string Checksum { get; set; } = string.Empty;

    /// <summary>Whether the segment data is compressed.</summary>
    public bool IsCompressed { get; set; }

    /// <summary>Compression algorithm used, if compressed.</summary>
    public string CompressionAlgorithm { get; set; } = string.Empty;
}
