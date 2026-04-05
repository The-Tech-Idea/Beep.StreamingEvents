using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.KeyValue;

/// <summary>
/// First-class Key-Value Store API backed by a compacted streaming topic.
/// Each bucket maps to topic <c>__kv_{BucketName}</c>.
/// </summary>
public interface IBeepKeyValueStore<TValue> : IAsyncDisposable
{
    /// <summary>Bucket name this store manages.</summary>
    string BucketName { get; }

    /// <summary>Gets the latest revision for <paramref name="key"/>, or <c>null</c> if not found.</summary>
    Task<KvEntry<TValue>> GetAsync(string key, CancellationToken ct = default);

    /// <summary>Puts a value for <paramref name="key"/> and returns the new revision entry.</summary>
    Task<KvEntry<TValue>> PutAsync(string key, TValue value, CancellationToken ct = default);

    /// <summary>Deletes <paramref name="key"/> by publishing a tombstone.</summary>
    Task DeleteAsync(string key, CancellationToken ct = default);

    /// <summary>Returns all keys currently in the bucket.</summary>
    Task<IReadOnlyList<string>> KeysAsync(CancellationToken ct = default);

    /// <summary>Returns revision history for <paramref name="key"/>, newest first.</summary>
    Task<IReadOnlyList<KvEntry<TValue>>> HistoryAsync(string key, int limit = 10, CancellationToken ct = default);

    /// <summary>
    /// Watches for changes. If <paramref name="key"/> is non-null, only that key is watched.
    /// If <c>null</c>, all key mutations are streamed.
    /// </summary>
    IAsyncEnumerable<KvEntry<TValue>> WatchAsync(string key = null, CancellationToken ct = default);

    /// <summary>Removes all revisions for <paramref name="key"/> (purge).</summary>
    Task PurgeAsync(string key, CancellationToken ct = default);

    /// <summary>Removes all keys and revisions from the bucket.</summary>
    Task PurgeAllAsync(CancellationToken ct = default);

    /// <summary>Returns a point-in-time status snapshot of the bucket.</summary>
    Task<KvBucketStatus> StatusAsync(CancellationToken ct = default);
}
