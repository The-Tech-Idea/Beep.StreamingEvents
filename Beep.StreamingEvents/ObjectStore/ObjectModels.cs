using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.ObjectStore;

// ── Enums ─────────────────────────────────────────────────────────────────────

/// <summary>Type of object-level mutation.</summary>
public enum ObjectWatchOperation
{
    Put,
    Delete
}

// ── Core models ───────────────────────────────────────────────────────────────

/// <summary>Metadata for a stored object.</summary>
public sealed class ObjectInfo
{
    /// <summary>Logical name / key of the object.</summary>
    public string Name { get; init; }

    /// <summary>Total size in bytes.</summary>
    public long SizeBytes { get; init; }

    /// <summary>Number of payload-store chunks.</summary>
    public int Chunks { get; init; }

    /// <summary>Hex-encoded SHA-256 checksum of the complete object.</summary>
    public string Checksum { get; init; }

    /// <summary>MIME content type.</summary>
    public string ContentType { get; init; }

    /// <summary>User-supplied metadata headers.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; }
        = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>IDs of payload-store chunks in order.</summary>
    public IReadOnlyList<string> ChunkIds { get; init; } = Array.Empty<string>();

    /// <summary>When the object was first stored.</summary>
    public DateTimeOffset Created { get; init; }

    /// <summary>When the object was last modified (overwritten).</summary>
    public DateTimeOffset Modified { get; init; }
}

/// <summary>Metadata supplied by the caller when putting an object.</summary>
public sealed class ObjectMeta
{
    /// <summary>MIME content type (e.g. <c>application/octet-stream</c>).</summary>
    public string ContentType { get; set; } = "application/octet-stream";

    /// <summary>User-supplied metadata headers.</summary>
    public IDictionary<string, string> Headers { get; set; }
        = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Size of each chunk in bytes. Default 128 KB.</summary>
    public int ChunkSizeBytes { get; set; } = 128 * 1024;
}

/// <summary>Result of a <c>Get</c> operation: metadata + raw data stream.</summary>
public sealed class ObjectResult : IDisposable
{
    public ObjectInfo Info { get; init; }

    /// <summary>Readable stream of the object's data. Caller must dispose.</summary>
    public System.IO.Stream Data { get; init; }

    public void Dispose() => Data?.Dispose();
}

/// <summary>Change notification emitted by <c>WatchAsync</c>.</summary>
public sealed class ObjectWatchEvent
{
    public string Name { get; init; }
    public ObjectWatchOperation Operation { get; init; }
    public ObjectInfo Info { get; init; }
}

// ── Configuration ─────────────────────────────────────────────────────────────

/// <summary>Configuration for an object store bucket.</summary>
public sealed class ObjectBucketConfig
{
    /// <summary>Bucket name. Maps to metadata topic <c>__obj_{BucketName}</c>.</summary>
    public string BucketName { get; set; }

    /// <summary>Default chunk size in bytes for multi-part uploads. Default 128 KB.</summary>
    public int DefaultChunkSizeBytes { get; set; } = 128 * 1024;

    /// <summary>Maximum object size in bytes. <c>null</c> = unlimited.</summary>
    public long? MaxObjectSizeBytes { get; set; }
}

/// <summary>Point-in-time status of an object store bucket.</summary>
public sealed class ObjectBucketStatus
{
    public string BucketName { get; init; }
    public long ObjectCount { get; init; }
    public long TotalSizeBytes { get; init; }
}
