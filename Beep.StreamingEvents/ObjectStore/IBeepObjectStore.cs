using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.ObjectStore;

/// <summary>
/// Large binary object store API built on top of the claim-check pattern.
/// Metadata is stored in a compacted topic; payload chunks live in <see cref="IPayloadStore"/>.
/// </summary>
public interface IBeepObjectStore : IAsyncDisposable
{
    /// <summary>Bucket name this store manages.</summary>
    string BucketName { get; }

    /// <summary>
    /// Stores an object. Large objects are automatically chunked.
    /// Returns the metadata record with checksum.
    /// </summary>
    Task<ObjectInfo> PutAsync(string name, Stream data, ObjectMeta meta = null, CancellationToken ct = default);

    /// <summary>
    /// Retrieves an object's data as a readable stream.
    /// Returns <c>null</c> if the object does not exist.
    /// </summary>
    Task<ObjectResult> GetAsync(string name, CancellationToken ct = default);

    /// <summary>Deletes an object and its payload chunks.</summary>
    Task DeleteAsync(string name, CancellationToken ct = default);

    /// <summary>Lists objects with an optional name prefix filter.</summary>
    Task<IReadOnlyList<ObjectInfo>> ListAsync(string prefix = null, CancellationToken ct = default);

    /// <summary>Returns metadata for the named object, or <c>null</c> if not found.</summary>
    Task<ObjectInfo> InfoAsync(string name, CancellationToken ct = default);

    /// <summary>Watches for object-level mutations.</summary>
    IAsyncEnumerable<ObjectWatchEvent> WatchAsync(CancellationToken ct = default);

    /// <summary>Returns a point-in-time status snapshot of the bucket.</summary>
    Task<ObjectBucketStatus> StatusAsync(CancellationToken ct = default);
}
