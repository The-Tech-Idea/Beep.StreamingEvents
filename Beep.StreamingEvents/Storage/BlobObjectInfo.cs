using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Storage;

/// <summary>
/// Metadata about a stored object returned by <see cref="IBlobObjectStore.ListAsync"/>.
/// </summary>
public sealed class BlobObjectInfo
{
    /// <summary>Object key (path within the bucket).</summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>Size in bytes.</summary>
    public long SizeBytes { get; init; }

    /// <summary>Last modified timestamp.</summary>
    public DateTimeOffset LastModified { get; init; }

    /// <summary>Content hash (e.g. ETag, MD5) if available.</summary>
    public string ContentHash { get; init; } = string.Empty;

    /// <summary>Custom metadata stored alongside the object.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } = new Dictionary<string, string>();
}
