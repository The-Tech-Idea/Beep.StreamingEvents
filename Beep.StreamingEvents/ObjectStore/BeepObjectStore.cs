using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.KeyValue;

namespace TheTechIdea.Beep.StreamandEvents.ObjectStore;

/// <summary>
/// Object store implementation.
/// <list type="bullet">
///   <item>Metadata → compacted topic <c>__obj_{BucketName}</c> (serialised <see cref="ObjectInfo"/>)</item>
///   <item>Payload  → <see cref="IPayloadStore"/> chunks (claim-check infrastructure)</item>
/// </list>
/// Large objects are split into configurable chunks, stored individually, and reassembled on read.
/// SHA-256 checksum verification on both upload and download.
/// </summary>
public sealed class BeepObjectStore : IBeepObjectStore
{
    private readonly IBrokerAdapter    _broker;
    private readonly IEventSerializer  _serializer;
    private readonly IPayloadStore     _payloadStore;
    private readonly ObjectBucketConfig _config;
    private readonly string            _topicName;
    private readonly ILogger<BeepObjectStore>? _logger;

    // In-memory metadata index: name → latest ObjectInfo
    private readonly ConcurrentDictionary<string, ObjectInfo> _index = new(StringComparer.Ordinal);
    private bool _snapshotLoaded;
    private readonly SemaphoreSlim _loadLock = new(1, 1);

    public string BucketName => _config.BucketName;

    public BeepObjectStore(
        IBrokerAdapter      broker,
        IEventSerializer    serializer,
        IPayloadStore       payloadStore,
        ObjectBucketConfig  config,
        ILogger<BeepObjectStore>? logger = null)
    {
        _broker       = broker       ?? throw new ArgumentNullException(nameof(broker));
        _serializer   = serializer   ?? throw new ArgumentNullException(nameof(serializer));
        _payloadStore = payloadStore ?? throw new ArgumentNullException(nameof(payloadStore));
        _config       = config       ?? throw new ArgumentNullException(nameof(config));
        _logger       = logger;

        if (string.IsNullOrWhiteSpace(config.BucketName))
            throw new ArgumentException("BucketName is required.", nameof(config));

        _topicName = $"__obj_{config.BucketName}";
    }

    // ── Put ───────────────────────────────────────────────────────────────────

    public async Task<ObjectInfo> PutAsync(string name, Stream data, ObjectMeta meta = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(data);
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        meta ??= new ObjectMeta();
        int chunkSize = meta.ChunkSizeBytes > 0 ? meta.ChunkSizeBytes : _config.DefaultChunkSizeBytes;

        // Read all data, chunk, compute checksum
        var chunkIds  = new List<string>();
        long totalSize = 0;

        using var sha = SHA256.Create();
        var buffer = new byte[chunkSize];
        int bytesRead;

        while ((bytesRead = await data.ReadAsync(buffer.AsMemory(0, chunkSize), ct).ConfigureAwait(false)) > 0)
        {
            sha.TransformBlock(buffer, 0, bytesRead, null, 0);
            totalSize += bytesRead;

            var chunk = new ReadOnlyMemory<byte>(buffer, 0, bytesRead);
            var entry = await _payloadStore.StoreAsync(chunk, meta.ContentType, ttl: null, ct).ConfigureAwait(false);
            chunkIds.Add(entry.ClaimId);
        }

        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        var checksum = Convert.ToHexString(sha.Hash).ToLowerInvariant();

        var now = DateTimeOffset.UtcNow;
        var info = new ObjectInfo
        {
            Name        = name,
            SizeBytes   = totalSize,
            Chunks      = chunkIds.Count,
            Checksum    = checksum,
            ContentType = meta.ContentType,
            Metadata    = new Dictionary<string, string>(meta.Headers ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase),
            ChunkIds    = chunkIds,
            Created     = _index.TryGetValue(name, out var existing) ? existing.Created : now,
            Modified    = now
        };

        // Publish metadata to compacted topic
        var payload  = _serializer.Serialize(info);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [StreamHeaderNames.KvKey]       = name,
            [StreamHeaderNames.KvOperation] = nameof(KvOperation.Put),
            [StreamHeaderNames.ObjChecksum] = checksum,
            [StreamHeaderNames.ObjChunkCount] = chunkIds.Count.ToString()
        };

        await _broker.PublishAsync(new BrokerPublishRequest
        {
            Topic        = _topicName,
            EventId      = Guid.NewGuid().ToString("N"),
            PartitionKey = name,
            PayloadBytes = payload.ToArray(),
            ContentType  = _serializer.ContentType,
            Headers      = headers
        }, ct).ConfigureAwait(false);

        _index[name] = info;
        return info;
    }

    // ── Get ───────────────────────────────────────────────────────────────────

    public async Task<ObjectResult> GetAsync(string name, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        if (!_index.TryGetValue(name, out var info))
            return null;

        // Reassemble chunks into a MemoryStream
        var output = new MemoryStream();
        using var sha = SHA256.Create();

        foreach (var chunkId in info.ChunkIds)
        {
            var chunkData = await _payloadStore.RetrieveAsync(chunkId, ct).ConfigureAwait(false);
            if (chunkData is null)
                throw new InvalidOperationException($"Missing chunk '{chunkId}' for object '{name}'.");

            var bytes = chunkData.Value.ToArray();
            sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
            await output.WriteAsync(bytes.AsMemory(), ct).ConfigureAwait(false);
        }

        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        var checksum = Convert.ToHexString(sha.Hash).ToLowerInvariant();

        if (!string.Equals(checksum, info.Checksum, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Checksum mismatch for object '{name}': expected {info.Checksum}, got {checksum}.");

        output.Position = 0;
        return new ObjectResult { Info = info, Data = output };
    }

    // ── Delete ────────────────────────────────────────────────────────────────

    public async Task DeleteAsync(string name, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        if (_index.TryRemove(name, out var existing))
        {
            // Delete payload chunks
            foreach (var chunkId in existing.ChunkIds)
                await _payloadStore.DeleteAsync(chunkId, ct).ConfigureAwait(false);
        }

        // Publish tombstone to metadata topic
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [StreamHeaderNames.KvKey]       = name,
            [StreamHeaderNames.KvOperation] = nameof(KvOperation.Delete)
        };

        await _broker.PublishAsync(new BrokerPublishRequest
        {
            Topic        = _topicName,
            EventId      = Guid.NewGuid().ToString("N"),
            PartitionKey = name,
            PayloadBytes = Array.Empty<byte>(),
            ContentType  = _serializer.ContentType,
            Headers      = headers
        }, ct).ConfigureAwait(false);
    }

    // ── List / Info ───────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ObjectInfo>> ListAsync(string prefix = null, CancellationToken ct = default)
    {
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        IEnumerable<ObjectInfo> items = _index.Values;
        if (!string.IsNullOrEmpty(prefix))
            items = items.Where(o => o.Name.StartsWith(prefix, StringComparison.Ordinal));

        return items.OrderBy(o => o.Name).ToList();
    }

    public async Task<ObjectInfo> InfoAsync(string name, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);
        return _index.TryGetValue(name, out var info) ? info : null;
    }

    // ── Watch ─────────────────────────────────────────────────────────────────

    public async IAsyncEnumerable<ObjectWatchEvent> WatchAsync(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);

        var subscribeReq = new BrokerSubscribeRequest
        {
            Topic           = _topicName,
            ConsumerGroupId = $"__obj_watch_{_config.BucketName}_{Guid.NewGuid():N}",
            AutoCommit      = true
        };

        await foreach (var msg in _broker.SubscribeAsync(subscribeReq, ct).ConfigureAwait(false))
        {
            if (msg.Headers is null) continue;
            if (!msg.Headers.TryGetValue(StreamHeaderNames.KvKey, out var name)) continue;
            msg.Headers.TryGetValue(StreamHeaderNames.KvOperation, out var opStr);

            if (string.Equals(opStr, nameof(KvOperation.Delete), StringComparison.OrdinalIgnoreCase))
            {
                yield return new ObjectWatchEvent
                {
                    Name      = name,
                    Operation = ObjectWatchOperation.Delete
                };
            }
            else if (msg.PayloadBytes is { Length: > 0 })
            {
                ObjectWatchEvent evt = null;
                try
                {
                    var info = _serializer.Deserialize<ObjectInfo>(msg.PayloadBytes);
                    if (info is not null)
                    {
                        evt = new ObjectWatchEvent
                        {
                            Name      = name,
                            Operation = ObjectWatchOperation.Put,
                            Info      = info
                        };
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(
                        ex,
                        "Object store watch skipped corrupted metadata for bucket {BucketName} object {ObjectName}.",
                        _config.BucketName,
                        name);
                }

                if (evt is not null)
                    yield return evt;
            }
        }
    }

    // ── Status ────────────────────────────────────────────────────────────────

    public async Task<ObjectBucketStatus> StatusAsync(CancellationToken ct = default)
    {
        await EnsureSnapshotAsync(ct).ConfigureAwait(false);
        return new ObjectBucketStatus
        {
            BucketName     = _config.BucketName,
            ObjectCount    = _index.Count,
            TotalSizeBytes = _index.Values.Sum(o => o.SizeBytes)
        };
    }

    // ── Snapshot bootstrap ────────────────────────────────────────────────────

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

            string tempGroup = $"__obj_bootstrap_{_config.BucketName}_{Guid.NewGuid():N}";
            var subscribeReq = new BrokerSubscribeRequest
            {
                Topic           = _topicName,
                ConsumerGroupId = tempGroup,
                AutoCommit      = false
            };

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

            try
            {
                await foreach (var msg in _broker.SubscribeAsync(subscribeReq, timeoutCts.Token).ConfigureAwait(false))
                {
                    if (msg.Headers is null) continue;
                    if (!msg.Headers.TryGetValue(StreamHeaderNames.KvKey, out var name)) continue;
                    msg.Headers.TryGetValue(StreamHeaderNames.KvOperation, out var opStr);

                    if (string.Equals(opStr, nameof(KvOperation.Delete), StringComparison.OrdinalIgnoreCase))
                    {
                        _index.TryRemove(name, out _);
                    }
                    else if (msg.PayloadBytes is { Length: > 0 })
                    {
                        try
                        {
                            var info = _serializer.Deserialize<ObjectInfo>(msg.PayloadBytes);
                            if (info is not null) _index[name] = info;
                        }
                        catch (Exception ex)
                        {
                            _logger?.LogWarning(
                                ex,
                                "Object store snapshot bootstrap skipped corrupted metadata for bucket {BucketName} object {ObjectName}.",
                                _config.BucketName,
                                name);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Timeout — topic fully consumed or empty
            }

            _snapshotLoaded = true;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    // ── Dispose ───────────────────────────────────────────────────────────────

    public ValueTask DisposeAsync()
    {
        _loadLock.Dispose();
        return default;
    }
}
