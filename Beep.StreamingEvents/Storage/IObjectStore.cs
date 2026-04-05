using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Storage;

/// <summary>
/// Abstraction over an object/blob storage system (S3, Azure Blob, GCS, or local filesystem).
/// Used by the tiered storage pipeline to store segment data in warm/cold/archive tiers.
/// </summary>
public interface IBlobObjectStore
{
    /// <summary>The provider name (e.g. <c>"filesystem"</c>, <c>"s3"</c>, <c>"azureblob"</c>).</summary>
    string ProviderName { get; }

    /// <summary>Store an object in the specified bucket/container.</summary>
    Task PutAsync(
        string bucket,
        string key,
        Stream data,
        IDictionary<string, string> metadata,
        CancellationToken ct = default);

    /// <summary>Retrieve an object as a readable stream. Returns null if not found.</summary>
    Task<Stream> GetAsync(string bucket, string key, CancellationToken ct = default);

    /// <summary>Delete an object. No-op if it doesn't exist.</summary>
    Task DeleteAsync(string bucket, string key, CancellationToken ct = default);

    /// <summary>Check whether an object exists.</summary>
    Task<bool> ExistsAsync(string bucket, string key, CancellationToken ct = default);

    /// <summary>List objects in a bucket with an optional key prefix.</summary>
    Task<IReadOnlyList<BlobObjectInfo>> ListAsync(
        string bucket,
        string prefix,
        CancellationToken ct = default);

    /// <summary>Get the size of an object in bytes. Returns null if not found.</summary>
    Task<long?> GetSizeAsync(string bucket, string key, CancellationToken ct = default);

    /// <summary>Ensure the bucket/container exists. Creates it if necessary.</summary>
    Task EnsureBucketAsync(string bucket, CancellationToken ct = default);
}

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
