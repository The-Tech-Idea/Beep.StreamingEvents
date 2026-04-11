using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.KeyValue;

/// <summary>
/// KV Store backed by a compacted broker topic (<c>__kv_{BucketName}</c>).
/// <list type="bullet">
///   <item><c>Put</c> → publish keyed message</item>
///   <item><c>Delete</c> → publish tombstone (empty payload)</item>
///   <item><c>Get</c> → read from in-memory snapshot</item>
///   <item><c>Watch</c> → live subscribe filtered by key</item>
/// </list>
/// </summary>
public sealed class BeepKeyValueStore<TValue> : IBeepKeyValueStore<TValue>
{
    private readonly IBrokerAdapter    _broker;
    private readonly IEventSerializer  _serializer;
    private readonly KvBucketConfig    _config;
    private readonly string            _topicName;
    private readonly ILogger<BeepKeyValueStore<TValue>>? _logger;

    // In-memory materialized snapshot: key → list of revisions (newest first)
    private readonly ConcurrentDictionary<string, List<KvEntry<TValue>>> _state = new(StringComparer.Ordinal);
    private long _globalRevision;
    private long _totalSizeBytes;
    private bool _snapshotLoaded;
    private readonly SemaphoreSlim _loadLock = new(1, 1);

    // Background watcher
    private CancellationTokenSource _watchCts;
    private Task _watchTask;

    public string BucketName => _config.BucketName;

    public BeepKeyValueStore(
        IBrokerAdapter   broker,
        IEventSerializer serializer,
        KvBucketConfig   config,
        ILogger<BeepKeyValueStore<TValue>>? logger = null)
    {
        _broker     = broker     ?? throw new ArgumentNullException(nameof(broker));
        _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        _config     = config     ?? throw new ArgumentNullException(nameof(config));
        _logger     = logger;

        if (string.IsNullOrWhiteSpace(config.BucketName))
            throw new ArgumentException("BucketName is required.", nameof(config));

        _topicName = $"__kv_{config.BucketName}";
    }

    // ── Public API ────────────────────────────────────────────────────────────

    public async Task<KvEntry<TValue>> GetAsync(string key, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        if (_state.TryGetValue(key, out var revisions) && revisions.Count > 0)
        {
            var latest = revisions[0];
            return latest.Operation == KvOperation.Delete ? null : latest;
        }

        return null;
    }

    public async Task<KvEntry<TValue>> PutAsync(string key, TValue value, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        var revision = Interlocked.Increment(ref _globalRevision);
        var payload  = _serializer.Serialize(value);
        var now      = DateTimeOffset.UtcNow;

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [StreamHeaderNames.KvKey]       = key,
            [StreamHeaderNames.KvRevision]  = revision.ToString(),
            [StreamHeaderNames.KvOperation] = nameof(KvOperation.Put)
        };

        var request = new BrokerPublishRequest
        {
            Topic        = _topicName,
            EventId      = Guid.NewGuid().ToString("N"),
            PartitionKey = key,
            PayloadBytes = payload.ToArray(),
            ContentType  = _serializer.ContentType,
            Headers      = headers
        };

        await _broker.PublishAsync(request, ct).ConfigureAwait(false);

        var entry = new KvEntry<TValue>
        {
            Key       = key,
            Value     = value,
            Revision  = revision,
            Created   = now,
            Operation = KvOperation.Put
        };

        ApplyEntry(entry);
        return entry;
    }

    public async Task DeleteAsync(string key, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        var revision = Interlocked.Increment(ref _globalRevision);

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [StreamHeaderNames.KvKey]       = key,
            [StreamHeaderNames.KvRevision]  = revision.ToString(),
            [StreamHeaderNames.KvOperation] = nameof(KvOperation.Delete)
        };

        var request = new BrokerPublishRequest
        {
            Topic        = _topicName,
            EventId      = Guid.NewGuid().ToString("N"),
            PartitionKey = key,
            PayloadBytes = Array.Empty<byte>(),
            ContentType  = _serializer.ContentType,
            Headers      = headers
        };

        await _broker.PublishAsync(request, ct).ConfigureAwait(false);

        ApplyEntry(new KvEntry<TValue>
        {
            Key       = key,
            Value     = default,
            Revision  = revision,
            Created   = DateTimeOffset.UtcNow,
            Operation = KvOperation.Delete
        });
    }

    public async Task<IReadOnlyList<string>> KeysAsync(CancellationToken ct = default)
    {
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        return _state
            .Where(kvp => kvp.Value.Count > 0 && kvp.Value[0].Operation != KvOperation.Delete)
            .Select(kvp => kvp.Key)
            .ToList();
    }

    public async Task<IReadOnlyList<KvEntry<TValue>>> HistoryAsync(string key, int limit = 10, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        if (_state.TryGetValue(key, out var revisions))
            return revisions.Take(limit).ToList();

        return Array.Empty<KvEntry<TValue>>();
    }

    public async IAsyncEnumerable<KvEntry<TValue>> WatchAsync(
        string key = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        var subscribeReq = new BrokerSubscribeRequest
        {
            Topic           = _topicName,
            ConsumerGroupId = $"__kv_watch_{_config.BucketName}_{Guid.NewGuid():N}",
            AutoCommit      = true
        };

        await foreach (var msg in _broker.SubscribeAsync(subscribeReq, ct).ConfigureAwait(false))
        {
            var entry = MessageToEntry(msg, "watch");
            if (entry is null) continue;
            if (key is not null && !string.Equals(entry.Key, key, StringComparison.Ordinal)) continue;

            yield return entry;
        }
    }

    public async Task PurgeAsync(string key, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        var revision = Interlocked.Increment(ref _globalRevision);

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [StreamHeaderNames.KvKey]       = key,
            [StreamHeaderNames.KvRevision]  = revision.ToString(),
            [StreamHeaderNames.KvOperation] = nameof(KvOperation.Purge)
        };

        var request = new BrokerPublishRequest
        {
            Topic        = _topicName,
            EventId      = Guid.NewGuid().ToString("N"),
            PartitionKey = key,
            PayloadBytes = Array.Empty<byte>(),
            ContentType  = _serializer.ContentType,
            Headers      = headers
        };

        await _broker.PublishAsync(request, ct).ConfigureAwait(false);

        // Remove all history for this key
        _state.TryRemove(key, out _);
    }

    public async Task PurgeAllAsync(CancellationToken ct = default)
    {
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        var keys = _state.Keys.ToList();
        foreach (var key in keys)
            await PurgeAsync(key, ct).ConfigureAwait(false);
    }

    public async Task<KvBucketStatus> StatusAsync(CancellationToken ct = default)
    {
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        var activeKeys = _state.Count(kvp => kvp.Value.Count > 0 && kvp.Value[0].Operation != KvOperation.Delete);
        var totalRevisions = _state.Values.Sum(v => (long)v.Count);

        return new KvBucketStatus
        {
            BucketName     = _config.BucketName,
            KeyCount       = activeKeys,
            TotalRevisions = totalRevisions,
            SizeBytes      = Interlocked.Read(ref _totalSizeBytes)
        };
    }

    // ── Snapshot bootstrap ────────────────────────────────────────────────────

    /// <summary>
    /// Loads the initial snapshot from the compacted topic on first access.
    /// Uses a semaphore to ensure only one load happens.
    /// </summary>
    private async Task EnsureSnapshotAsync(CancellationToken ct)
    {
        if (_snapshotLoaded) return;

        await _loadLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_snapshotLoaded) return;

            await _broker.EnsureTopicAsync(new TopicDescriptor
            {
                TopicName         = _topicName,
                PartitionCount    = 1
            }, ct).ConfigureAwait(false);

            string tempGroup = $"__kv_bootstrap_{_config.BucketName}_{Guid.NewGuid():N}";
            var subscribeReq = new BrokerSubscribeRequest
            {
                Topic           = _topicName,
                ConsumerGroupId = tempGroup,
                AutoCommit      = false
            };

            // Read with a short timeout — the topic may be empty
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

            try
            {
                await foreach (var msg in _broker.SubscribeAsync(subscribeReq, timeoutCts.Token).ConfigureAwait(false))
                {
                    var entry = MessageToEntry(msg, "snapshot bootstrap");
                    if (entry is not null) ApplyEntry(entry);
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Timeout during bootstrap — topic fully consumed or empty
            }

            _snapshotLoaded = true;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private KvEntry<TValue>? MessageToEntry(BrokerMessage msg, string source)
    {
        if (msg.Headers is null) return null;
        if (!msg.Headers.TryGetValue(StreamHeaderNames.KvKey, out var key)) return null;

        msg.Headers.TryGetValue(StreamHeaderNames.KvRevision, out var revStr);
        long.TryParse(revStr, out var revision);

        msg.Headers.TryGetValue(StreamHeaderNames.KvOperation, out var opStr);
        if (!Enum.TryParse<KvOperation>(opStr, true, out var operation))
            operation = KvOperation.Put;

        TValue value = default;
        if (operation == KvOperation.Put && msg.PayloadBytes is { Length: > 0 })
        {
            try { value = _serializer.Deserialize<TValue>(msg.PayloadBytes); }
            catch (Exception ex)
            {
                _logger?.LogWarning(
                    ex,
                    "KV store {Source} skipped corrupted metadata for bucket {BucketName} key {Key}.",
                    source,
                    _config.BucketName,
                    key);
                return null;
            }
        }

        return new KvEntry<TValue>
        {
            Key       = key,
            Value     = value,
            Revision  = revision,
            Created   = DateTimeOffset.UtcNow,
            Operation = operation
        };
    }

    private void ApplyEntry(KvEntry<TValue> entry)
    {
        var revisions = _state.GetOrAdd(entry.Key, _ => new List<KvEntry<TValue>>());

        lock (revisions)
        {
            revisions.Insert(0, entry);

            // Trim history beyond configured limit
            if (_config.MaxHistoryPerKey > 0)
            {
                while (revisions.Count > _config.MaxHistoryPerKey)
                    revisions.RemoveAt(revisions.Count - 1);
            }
        }

        if (entry.Operation == KvOperation.Put && entry.Value is not null)
        {
            var bytes = _serializer.Serialize(entry.Value);
            Interlocked.Add(ref _totalSizeBytes, bytes.Length);
        }
    }

    // ── Dispose ───────────────────────────────────────────────────────────────

    public async ValueTask DisposeAsync()
    {
        if (_watchCts is not null)
        {
            await _watchCts.CancelAsync().ConfigureAwait(false);
            if (_watchTask is not null)
            {
                try { await _watchTask.ConfigureAwait(false); }
                catch (OperationCanceledException) { }
            }
            _watchCts.Dispose();
        }

        _loadLock.Dispose();
    }
}
