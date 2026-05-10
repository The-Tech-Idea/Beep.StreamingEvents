using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.KeyValue;
using TheTechIdea.Beep.StreamandEvents.ObjectStore;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // ── Optional KV / Object Store services ──────────────────────────────────
    private IBrokerAdapter?   _kvBroker;
    private IEventSerializer? _kvSerializer;
    private IPayloadStore?    _kvPayloadStore;

    private readonly ConcurrentDictionary<string, KvBucketConfig>     _kvBuckets  = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ObjectBucketConfig> _objBuckets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Sets the broker/serializer/payload-store used by KV and Object Store admin methods.
    /// </summary>
    public void SetKvObjectStoreServices(
        IBrokerAdapter   broker,
        IEventSerializer serializer,
        IPayloadStore?   payloadStore = null)
    {
        _kvBroker       = broker;
        _kvSerializer   = serializer;
        _kvPayloadStore = payloadStore;
    }

    // ═══════════════════════════════════════════════════════════════════════════
    //  Phase 8a — Key-Value Buckets
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<OperationResult<IReadOnlyList<KvBucketSummaryDto>>> ListKvBucketsAsync(CancellationToken ct = default)
    {
        if (_kvBroker is null || _kvSerializer is null)
            return OperationResult<IReadOnlyList<KvBucketSummaryDto>>.Fail("KV store not configured.", 501);

        var results = new List<KvBucketSummaryDto>();
        foreach (var cfg in _kvBuckets.Values)
        {
            var store = new BeepKeyValueStore<object>(_kvBroker, _kvSerializer, cfg);
            await using (store.ConfigureAwait(false))
            {
                var status = await store.StatusAsync(ct).ConfigureAwait(false);
                results.Add(new KvBucketSummaryDto
                {
                    BucketName     = cfg.BucketName,
                    KeyCount       = status.KeyCount,
                    TotalRevisions = status.TotalRevisions,
                    SizeBytes      = status.SizeBytes
                });
            }
        }

        return OperationResult<IReadOnlyList<KvBucketSummaryDto>>.Ok(results);
    }

    public Task<OperationResult<KvBucketDetailDto>> CreateKvBucketAsync(
        CreateKvBucketViewModel vm, CancellationToken ct = default)
    {
        if (_kvBroker is null)
            return Task.FromResult(OperationResult<KvBucketDetailDto>.Fail("KV store not configured.", 501));

        if (string.IsNullOrWhiteSpace(vm?.BucketName))
            return Task.FromResult(OperationResult<KvBucketDetailDto>.Fail("BucketName is required.", 400));

        var config = new KvBucketConfig
        {
            BucketName         = vm.BucketName,
            MaxHistoryPerKey   = vm.MaxHistoryPerKey > 0 ? vm.MaxHistoryPerKey : 1,
            TTL                = vm.TtlSeconds.HasValue ? TimeSpan.FromSeconds(vm.TtlSeconds.Value) : null,
            MaxBucketSizeBytes = vm.MaxBucketSizeBytes,
            MaxKeys            = vm.MaxKeys
        };

        if (!_kvBuckets.TryAdd(config.BucketName, config))
            return Task.FromResult(OperationResult<KvBucketDetailDto>.Fail($"KV bucket '{config.BucketName}' already exists.", 409));

        var dto = new KvBucketDetailDto
        {
            BucketName         = config.BucketName,
            MaxHistoryPerKey   = config.MaxHistoryPerKey,
            TtlSeconds         = config.TTL?.TotalSeconds,
            MaxBucketSizeBytes = config.MaxBucketSizeBytes,
            MaxKeys            = config.MaxKeys,
            KeyCount           = 0,
            TotalRevisions     = 0,
            SizeBytes          = 0
        };

        return Task.FromResult(OperationResult<KvBucketDetailDto>.Ok(dto));
    }

    public Task<OperationResult<bool>> DeleteKvBucketAsync(string bucketName, CancellationToken ct = default)
    {
        if (_kvBroker is null)
            return Task.FromResult(OperationResult<bool>.Fail("KV store not configured.", 501));

        return _kvBuckets.TryRemove(bucketName, out _)
            ? Task.FromResult(OperationResult<bool>.Ok(true))
            : Task.FromResult(OperationResult<bool>.NotFound($"KV bucket '{bucketName}' not found."));
    }

    public async Task<OperationResult<KvBucketDetailDto>> GetKvBucketStatusAsync(
        string bucketName, CancellationToken ct = default)
    {
        if (_kvBroker is null || _kvSerializer is null)
            return OperationResult<KvBucketDetailDto>.Fail("KV store not configured.", 501);

        if (!_kvBuckets.TryGetValue(bucketName, out var config))
            return OperationResult<KvBucketDetailDto>.NotFound($"KV bucket '{bucketName}' not found.");

        var store = new BeepKeyValueStore<object>(_kvBroker, _kvSerializer, config);
        await using (store.ConfigureAwait(false))
        {
            var status = await store.StatusAsync(ct).ConfigureAwait(false);

            return OperationResult<KvBucketDetailDto>.Ok(new KvBucketDetailDto
            {
                BucketName         = config.BucketName,
                MaxHistoryPerKey   = config.MaxHistoryPerKey,
                TtlSeconds         = config.TTL?.TotalSeconds,
                MaxBucketSizeBytes = config.MaxBucketSizeBytes,
                MaxKeys            = config.MaxKeys,
                KeyCount           = status.KeyCount,
                TotalRevisions     = status.TotalRevisions,
                SizeBytes          = status.SizeBytes
            });
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    //  Phase 8b — Object Store Buckets
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<OperationResult<IReadOnlyList<ObjectBucketSummaryDto>>> ListObjectBucketsAsync(CancellationToken ct = default)
    {
        if (_kvBroker is null || _kvSerializer is null || _kvPayloadStore is null)
            return OperationResult<IReadOnlyList<ObjectBucketSummaryDto>>.Fail("Object store not configured.", 501);

        var results = new List<ObjectBucketSummaryDto>();
        foreach (var cfg in _objBuckets.Values)
        {
            var store = CreateObjectStore(cfg);
            await using (store.ConfigureAwait(false))
            {
                var status = await store.StatusAsync(ct).ConfigureAwait(false);
                results.Add(new ObjectBucketSummaryDto
                {
                    BucketName     = cfg.BucketName,
                    ObjectCount    = status.ObjectCount,
                    TotalSizeBytes = status.TotalSizeBytes
                });
            }
        }

        return OperationResult<IReadOnlyList<ObjectBucketSummaryDto>>.Ok(results);
    }

    public Task<OperationResult<ObjectBucketDetailDto>> CreateObjectBucketAsync(
        CreateObjectBucketViewModel vm, CancellationToken ct = default)
    {
        if (_kvBroker is null || _kvPayloadStore is null)
            return Task.FromResult(OperationResult<ObjectBucketDetailDto>.Fail("Object store not configured.", 501));

        if (string.IsNullOrWhiteSpace(vm?.BucketName))
            return Task.FromResult(OperationResult<ObjectBucketDetailDto>.Fail("BucketName is required.", 400));

        var config = new ObjectBucketConfig
        {
            BucketName            = vm.BucketName,
            DefaultChunkSizeBytes = vm.DefaultChunkSizeBytes > 0 ? vm.DefaultChunkSizeBytes : 128 * 1024,
            MaxObjectSizeBytes    = vm.MaxObjectSizeBytes
        };

        if (!_objBuckets.TryAdd(config.BucketName, config))
            return Task.FromResult(OperationResult<ObjectBucketDetailDto>.Fail($"Object bucket '{config.BucketName}' already exists.", 409));

        var dto = new ObjectBucketDetailDto
        {
            BucketName            = config.BucketName,
            DefaultChunkSizeBytes = config.DefaultChunkSizeBytes,
            MaxObjectSizeBytes    = config.MaxObjectSizeBytes,
            ObjectCount           = 0,
            TotalSizeBytes        = 0
        };

        return Task.FromResult(OperationResult<ObjectBucketDetailDto>.Ok(dto));
    }

    public Task<OperationResult<bool>> DeleteObjectBucketAsync(string bucketName, CancellationToken ct = default)
    {
        if (_kvBroker is null || _kvPayloadStore is null)
            return Task.FromResult(OperationResult<bool>.Fail("Object store not configured.", 501));

        return _objBuckets.TryRemove(bucketName, out _)
            ? Task.FromResult(OperationResult<bool>.Ok(true))
            : Task.FromResult(OperationResult<bool>.NotFound($"Object bucket '{bucketName}' not found."));
    }

    public async Task<OperationResult<ObjectBucketDetailDto>> GetObjectBucketStatusAsync(
        string bucketName, CancellationToken ct = default)
    {
        if (_kvBroker is null || _kvSerializer is null || _kvPayloadStore is null)
            return OperationResult<ObjectBucketDetailDto>.Fail("Object store not configured.", 501);

        if (!_objBuckets.TryGetValue(bucketName, out var config))
            return OperationResult<ObjectBucketDetailDto>.NotFound($"Object bucket '{bucketName}' not found.");

        var store = CreateObjectStore(config);
        await using (store.ConfigureAwait(false))
        {
            var status = await store.StatusAsync(ct).ConfigureAwait(false);

            return OperationResult<ObjectBucketDetailDto>.Ok(new ObjectBucketDetailDto
            {
                BucketName            = config.BucketName,
                DefaultChunkSizeBytes = config.DefaultChunkSizeBytes,
                MaxObjectSizeBytes    = config.MaxObjectSizeBytes,
                ObjectCount           = status.ObjectCount,
                TotalSizeBytes        = status.TotalSizeBytes
            });
        }
    }

    private IBeepObjectStore CreateObjectStore(ObjectBucketConfig config)
    {
        if (_kvBroker is null || _kvSerializer is null || _kvPayloadStore is null)
            throw new InvalidOperationException("Object store services are not configured.");

        return BeepObjectStoreFactory.Create(_kvBroker, _kvSerializer, _kvPayloadStore, config);
    }
}
