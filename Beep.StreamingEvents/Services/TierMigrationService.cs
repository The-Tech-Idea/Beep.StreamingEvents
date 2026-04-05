using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Models;
using TheTechIdea.Beep.StreamandEvents.ObjectStore;
using TheTechIdea.Beep.StreamandEvents.Storage;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Background service that migrates storage segments from hot → warm → cold tiers
/// based on age thresholds defined in <see cref="TieredStorageConfig"/>.
/// <para>
/// <b>Metrics note (R3-P4-03 Invariant C-2):</b> All counter properties
/// (<see cref="TotalSegmentsMigrated"/>, <see cref="TotalBytesMigrated"/>,
/// <see cref="TotalCyclesRun"/>) are per-process counters. They reset to zero on
/// restart. Operational dashboards must not treat them as lifetime cumulative values.
/// </para>
/// </summary>
public sealed class TierMigrationService : ITierMigrationService
{
    private readonly IStreamStorageProvider _hotStorage;
    private readonly IHotSegmentCatalog? _hotSegmentCatalog;
    private readonly IBlobObjectStore _objectStore;
    private readonly TieredStorageConfig _config;
    private readonly ILogger<TierMigrationService> _logger;

    // ── Segment tier index (in-memory; rebuilt on startup from object store listing) ──
    private readonly ConcurrentDictionary<string, SegmentTierInfo> _tierIndex = new();

    // ── Metrics ───────────────────────────────────────────────────────────
    private long _totalSegmentsMigrated;
    private long _totalBytesMigrated;
    private long _totalCyclesRun;
    private string _currentTopic;
    private string _currentTier;
    private DateTimeOffset? _lastCycleAt;

    public long TotalSegmentsMigrated => Interlocked.Read(ref _totalSegmentsMigrated);
    public long TotalBytesMigrated => Interlocked.Read(ref _totalBytesMigrated);
    public long TotalCyclesRun => Interlocked.Read(ref _totalCyclesRun);
    public DateTimeOffset? LastCycleAt => _lastCycleAt;
    public string CurrentTopic => _currentTopic;
    public string CurrentTier => _currentTier;
    public bool IsRunning { get; private set; }

    /// <summary>Read-only view of the tier index for queries.</summary>
    public IReadOnlyDictionary<string, SegmentTierInfo> TierIndex => _tierIndex;

    public TierMigrationService(
        IStreamStorageProvider hotStorage,
        IBlobObjectStore objectStore,
        TieredStorageConfig config,
        ILogger<TierMigrationService> logger = null)
    {
        _hotStorage = hotStorage ?? throw new ArgumentNullException(nameof(hotStorage));
        _hotSegmentCatalog = hotStorage as IHotSegmentCatalog;
        _objectStore = objectStore ?? throw new ArgumentNullException(nameof(objectStore));
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _logger = logger;
    }

    public TierMigrationService(
        IStreamStorageProvider hotStorage,
        Func<string, IBeepObjectStore> objectStoreFactory,
        TieredStorageConfig config,
        ILogger<TierMigrationService> logger = null)
        : this(
            hotStorage,
            BlobObjectStoreFactory.Create(objectStoreFactory),
            config,
            logger)
    {
        ArgumentNullException.ThrowIfNull(objectStoreFactory);
    }

    /// <summary>
    /// Runs the tier migration loop until <paramref name="ct"/> is cancelled.
    /// </summary>
    public async Task RunAsync(CancellationToken ct = default)
    {
        if (!_config.Enabled)
        {
            _logger?.LogInformation("TierMigrationService: tiered storage is disabled, exiting");
            return;
        }

        _logger?.LogInformation("TierMigrationService started (interval: {Interval})", _config.MigrationInterval);
        IsRunning = true;

        try
        {
            // Rebuild tier index from durable store before first cycle (R3-P4-03 Gap G-1)
            await RebuildTierIndexAsync(ct).ConfigureAwait(false);

            using var timer = new PeriodicTimer(_config.MigrationInterval);
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                await MigrateOnceAsync(ct).ConfigureAwait(false);
            }
        }
        finally
        {
            IsRunning = false;
        }
    }

    /// <summary>
    /// Runs a single migration cycle across all topics. Safe to call manually.
    /// </summary>
    public async Task MigrateOnceAsync(CancellationToken ct = default)
    {
        Interlocked.Increment(ref _totalCyclesRun);
        _lastCycleAt = DateTimeOffset.UtcNow;

        IReadOnlyList<string> topics;
        try
        {
            topics = await _hotStorage.ListTopicsAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "TierMigrationService: failed to list topics");
            return;
        }

        foreach (var topic in topics)
        {
            if (ct.IsCancellationRequested) break;
            _currentTopic = topic;

            try
            {
                var meta = await _hotStorage.GetTopicMetadataAsync(topic, ct).ConfigureAwait(false);
                if (meta is null) continue;

                for (int partition = 0; partition < meta.PartitionCount; partition++)
                {
                    if (ct.IsCancellationRequested) break;
                    await MigratePartitionAsync(topic, partition, meta.Config, ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "TierMigrationService: error processing topic {Topic}", topic);
            }
        }

        _currentTopic = null;
        _currentTier = null;
    }

    /// <summary>
    /// Gets the tier distribution for a specific topic.
    /// </summary>
    public TierDistribution GetTierDistribution(string topic)
    {
        var segments = _tierIndex.Values.Where(s => s.Topic == topic).ToList();
        return new TierDistribution
        {
            Topic = topic,
            HotSegments = segments.Count(s => s.CurrentTier == TierLevel.Hot),
            HotSizeBytes = segments.Where(s => s.CurrentTier == TierLevel.Hot).Sum(s => s.StoredSizeBytes),
            WarmSegments = segments.Count(s => s.CurrentTier == TierLevel.Warm),
            WarmSizeBytes = segments.Where(s => s.CurrentTier == TierLevel.Warm).Sum(s => s.StoredSizeBytes),
            ColdSegments = segments.Count(s => s.CurrentTier == TierLevel.Cold),
            ColdSizeBytes = segments.Where(s => s.CurrentTier == TierLevel.Cold).Sum(s => s.StoredSizeBytes),
            ArchiveSegments = segments.Count(s => s.CurrentTier == TierLevel.Archive),
            ArchiveSizeBytes = segments.Where(s => s.CurrentTier == TierLevel.Archive).Sum(s => s.StoredSizeBytes),
        };
    }

    // ── Private implementation ────────────────────────────────────────────

    private async Task MigratePartitionAsync(string topic, int partition,
        TopicStorageConfig topicConfig, CancellationToken ct)
    {
        await RefreshHotSegmentsAsync(topic, partition, ct).ConfigureAwait(false);

        // Migrate hot → warm (if warm tier configured)
        if (_config.Warm is { } warmCfg)
        {
            _currentTier = "Warm";
            await MigrateSegmentsToTierAsync(topic, partition, TierLevel.Hot, TierLevel.Warm, warmCfg, ct)
                .ConfigureAwait(false);
        }

        // Migrate warm → cold (if cold tier configured)
        if (_config.Cold is { } coldCfg)
        {
            _currentTier = "Cold";
            await MigrateSegmentsToTierAsync(topic, partition, TierLevel.Warm, TierLevel.Cold, coldCfg, ct)
                .ConfigureAwait(false);
        }

        // Migrate cold → archive (if archive tier configured)
        if (_config.Archive is { } archiveCfg)
        {
            _currentTier = "Archive";
            await MigrateSegmentsToTierAsync(topic, partition, TierLevel.Cold, TierLevel.Archive, archiveCfg, ct)
                .ConfigureAwait(false);
        }
    }

    private async Task RefreshHotSegmentsAsync(string topic, int partition, CancellationToken ct)
    {
        if (_hotSegmentCatalog is null)
            return;

        IReadOnlyList<HotSegmentDescriptor> segments;
        try
        {
            segments = await _hotSegmentCatalog.ListSegmentsAsync(topic, partition, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex,
                "TierMigrationService: failed to enumerate provider-native hot segments for {Topic}/p{Partition}",
                topic, partition);
            return;
        }

        var liveHotKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var segment in segments)
        {
            var key = BuildTierIndexKey(topic, partition, segment.SegmentId);
            liveHotKeys.Add(key);

            if (_tierIndex.TryGetValue(key, out var existing) && existing.CurrentTier != TierLevel.Hot)
                continue;

            _tierIndex[key] = new SegmentTierInfo
            {
                Topic = segment.Topic,
                Partition = segment.Partition,
                SegmentId = segment.SegmentId,
                StartOffset = segment.StartOffset,
                EndOffset = segment.EndOffset,
                OriginalSizeBytes = segment.SizeBytes,
                StoredSizeBytes = segment.SizeBytes,
                CurrentTier = TierLevel.Hot,
                CreatedAt = segment.CreatedAt,
            };
        }

        var staleHotKeys = _tierIndex
            .Where(kvp => kvp.Value.Topic == topic
                && kvp.Value.Partition == partition
                && kvp.Value.CurrentTier == TierLevel.Hot
                && !liveHotKeys.Contains(kvp.Key))
            .Select(kvp => kvp.Key)
            .ToList();

        foreach (var staleHotKey in staleHotKeys)
            _tierIndex.TryRemove(staleHotKey, out _);
    }

    private async Task MigrateSegmentsToTierAsync(string topic, int partition,
        TierLevel sourceTier, TierLevel targetTier, TierConfig tierCfg, CancellationToken ct)
    {
        var cutoff = DateTimeOffset.UtcNow - tierCfg.AgeThreshold;

        // Find segments in the source tier that are older than the threshold
        var candidates = _tierIndex.Values
            .Where(s => s.Topic == topic && s.Partition == partition
                        && s.CurrentTier == sourceTier && s.CreatedAt < cutoff)
            .OrderBy(s => s.StartOffset)
            .ToList();

        foreach (var segment in candidates)
        {
            if (ct.IsCancellationRequested) break;

            try
            {
                await MigrateSegmentAsync(segment, targetTier, tierCfg, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "TierMigrationService: failed to migrate segment {Segment} from {Source} to {Target}",
                    segment.SegmentId, sourceTier, targetTier);
            }
        }
    }

    /// <summary>
    /// Migrates a single segment to the target tier.
    /// <para>
    /// <b>Orphaned blobs (R3-P4-03 Gap G-2):</b> If this method succeeds writing the body but
    /// fails before writing metadata, the orphaned body blob will be idempotently overwritten
    /// on the next migration cycle. No explicit cleanup is required.
    /// </para>
    /// <para>
    /// <b>Migration progress (R3-P4-03 Gap G-5):</b> There is no per-segment checkpoint beyond
    /// the object-store presence check. The design relies on idempotent writes (MS-1, MS-2)
    /// rather than a durable progress journal.
    /// </para>
    /// </summary>
    private async Task MigrateSegmentAsync(SegmentTierInfo segment,
        TierLevel targetTier, TierConfig tierCfg, CancellationToken ct)
    {
        var bucket = tierCfg.BucketName;
        var key = BuildObjectKey(segment, tierCfg);

        await _objectStore.EnsureBucketAsync(bucket, ct).ConfigureAwait(false);

        // Read segment data from source
        Stream sourceData = await ReadSegmentFromSourceAsync(segment, ct).ConfigureAwait(false);
        if (sourceData is null)
        {
            _logger?.LogWarning("TierMigrationService: segment {Segment} data not found, skipping", segment.SegmentId);
            return;
        }

        long storedSize;
        string checksum;

        using (sourceData)
        {
            Stream dataToStore;
            bool compressed = tierCfg.CompressOnMigrate;

            if (compressed)
            {
                var compressedStream = new MemoryStream();
                using (var gzip = new GZipStream(compressedStream, CompressionLevel.Optimal, leaveOpen: true))
                {
                    await sourceData.CopyToAsync(gzip, ct).ConfigureAwait(false);
                }
                compressedStream.Position = 0;
                dataToStore = compressedStream;
            }
            else
            {
                if (sourceData.CanSeek)
                    sourceData.Position = 0;
                dataToStore = sourceData;
            }

            // Compute checksum
            using var checksumStream = new MemoryStream();
            await dataToStore.CopyToAsync(checksumStream, ct).ConfigureAwait(false);
            checksum = ComputeSha256(checksumStream.ToArray());
            storedSize = checksumStream.Length;
            checksumStream.Position = 0;

            var metadata = new Dictionary<string, string>
            {
                ["topic"] = segment.Topic,
                ["partition"] = segment.Partition.ToString(),
                ["startOffset"] = segment.StartOffset.ToString(),
                ["endOffset"] = segment.EndOffset.ToString(),
                ["originalSize"] = segment.OriginalSizeBytes.ToString(),
                ["compressed"] = compressed.ToString(),
                ["checksum"] = checksum,
                ["sourceTier"] = segment.CurrentTier.ToString(),
                ["migratedAt"] = DateTimeOffset.UtcNow.ToString("O"),
            };

            await _objectStore.PutAsync(bucket, key, checksumStream, metadata, ct)
                .ConfigureAwait(false);
        }

        // Verify if configured
        if (_config.VerifyAfterMigration)
        {
            var exists = await _objectStore.ExistsAsync(bucket, key, ct).ConfigureAwait(false);
            if (!exists)
                throw new InvalidOperationException($"Verification failed: object {key} not found after upload");

            var remoteSize = await _objectStore.GetSizeAsync(bucket, key, ct).ConfigureAwait(false);
            if (remoteSize != storedSize)
                throw new InvalidOperationException($"Verification failed: size mismatch for {key} (expected {storedSize}, got {remoteSize})");
        }

        // Update tier index
        segment.CurrentTier = targetTier;
        segment.MigratedAt = DateTimeOffset.UtcNow;
        segment.TierLocation = $"{bucket}/{key}";
        segment.StoredSizeBytes = storedSize;
        segment.IsCompressed = tierCfg.CompressOnMigrate;
        segment.CompressionAlgorithm = tierCfg.CompressOnMigrate ? tierCfg.CompressionAlgorithm : string.Empty;
        segment.Checksum = checksum;

        Interlocked.Increment(ref _totalSegmentsMigrated);
        Interlocked.Add(ref _totalBytesMigrated, storedSize);

        _logger?.LogInformation(
            "Migrated segment {Segment} ({Bytes} bytes) to {Tier}: {Location}",
            segment.SegmentId, storedSize, targetTier, segment.TierLocation);
    }

    private async Task<Stream> ReadSegmentFromSourceAsync(SegmentTierInfo segment, CancellationToken ct)
    {
        if (segment.CurrentTier == TierLevel.Hot)
        {
            // Read from the hot storage provider
            var messages = await _hotStorage.ReadAsync(
                segment.Topic, segment.Partition, segment.StartOffset,
                (int)(segment.EndOffset - segment.StartOffset + 1), ct).ConfigureAwait(false);

            if (messages is null || messages.Count == 0) return null;

            // Serialize messages to a stream
            var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true);

            writer.Write(messages.Count);
            foreach (var msg in messages)
            {
                writer.Write(msg.Offset);
                writer.Write(msg.Key ?? string.Empty);
                writer.Write(msg.Value?.Length ?? 0);
                if (msg.Value is { Length: > 0 }) writer.Write(msg.Value);
                writer.Write(msg.Timestamp.ToBinary());
                writer.Write(msg.EventType ?? string.Empty);
                writer.Write(msg.EventId ?? string.Empty);

                var headerCount = msg.Headers?.Count ?? 0;
                writer.Write(headerCount);
                if (msg.Headers is not null)
                {
                    foreach (var kv in msg.Headers)
                    {
                        writer.Write(kv.Key);
                        writer.Write(kv.Value ?? string.Empty);
                    }
                }
            }

            writer.Flush();
            ms.Position = 0;
            return ms;
        }
        else
        {
            // Read from the object store (previous tier)
            var location = segment.TierLocation;
            if (string.IsNullOrEmpty(location)) return null;

            var slash = location.IndexOf('/');
            if (slash < 0) return null;
            var bucket = location[..slash];
            var key = location[(slash + 1)..];

            var stream = await _objectStore.GetAsync(bucket, key, ct).ConfigureAwait(false);
            if (stream is null) return null;

            // Decompress if needed
            if (segment.IsCompressed)
            {
                var decompressed = new MemoryStream();
                using (var gzip = new GZipStream(stream, CompressionMode.Decompress))
                {
                    await gzip.CopyToAsync(decompressed, ct).ConfigureAwait(false);
                }
                decompressed.Position = 0;
                return decompressed;
            }

            return stream;
        }
    }

    /// <summary>
    /// Reads messages from a tiered segment, transparently decompressing and deserializing.
    /// This is used by the <see cref="TieredReadRouter"/> to serve reads from non-hot tiers.
    /// </summary>
    public async Task<IReadOnlyList<StoredMessage>> ReadFromTierAsync(
        SegmentTierInfo segment, long fromOffset, int maxCount, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(segment.TierLocation))
            return [];

        var slash = segment.TierLocation.IndexOf('/');
        if (slash < 0) return [];
        var bucket = segment.TierLocation[..slash];
        var key = segment.TierLocation[(slash + 1)..];

        var stream = await _objectStore.GetAsync(bucket, key, ct).ConfigureAwait(false);
        if (stream is null) return [];

        Stream dataStream = stream;
        if (segment.IsCompressed)
        {
            var decompressed = new MemoryStream();
            using (var gzip = new GZipStream(stream, CompressionMode.Decompress))
            {
                await gzip.CopyToAsync(decompressed, ct).ConfigureAwait(false);
            }
            decompressed.Position = 0;
            dataStream = decompressed;
        }

        using var reader = new BinaryReader(dataStream, System.Text.Encoding.UTF8, leaveOpen: false);
        var count = reader.ReadInt32();
        var results = new List<StoredMessage>();

        for (int i = 0; i < count && results.Count < maxCount; i++)
        {
            var offset = reader.ReadInt64();
            var msgKey = reader.ReadString();
            var valueLen = reader.ReadInt32();
            var value = valueLen > 0 ? reader.ReadBytes(valueLen) : [];
            var timestamp = DateTime.FromBinary(reader.ReadInt64());
            var eventType = reader.ReadString();
            var eventId = reader.ReadString();

            var headerCount = reader.ReadInt32();
            var headers = new Dictionary<string, string>(headerCount);
            for (int h = 0; h < headerCount; h++)
            {
                var hk = reader.ReadString();
                var hv = reader.ReadString();
                headers[hk] = hv;
            }

            if (offset < fromOffset) continue;

            results.Add(new StoredMessage
            {
                Offset = offset,
                Key = msgKey,
                Value = value,
                Timestamp = timestamp,
                EventType = eventType,
                EventId = eventId,
                Headers = headers,
            });
        }

        return results;
    }

    /// <summary>
    /// Registers a segment in the tier index (called by providers on segment creation).
    /// </summary>
    public void RegisterHotSegment(string topic, int partition, string segmentId,
        long startOffset, long endOffset, long sizeBytes, DateTimeOffset createdAt)
    {
        var key = BuildTierIndexKey(topic, partition, segmentId);
        _tierIndex[key] = new SegmentTierInfo
        {
            Topic = topic,
            Partition = partition,
            SegmentId = segmentId,
            StartOffset = startOffset,
            EndOffset = endOffset,
            OriginalSizeBytes = sizeBytes,
            StoredSizeBytes = sizeBytes,
            CurrentTier = TierLevel.Hot,
            CreatedAt = createdAt,
        };
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    /// <summary>
    /// Rebuilds the in-memory tier index by listing all <c>.meta</c> sidecars in the
    /// object store across all configured tier buckets (R3-P4-03 Gap G-1).
    /// <para>
    /// Hot-tier segments are NOT stored in the object store and therefore are not
    /// present in the rebuilt index (Invariant D-2). <see cref="TieredReadRouter"/>
    /// falls back to the hot provider on cache miss, so reads during rebuild are safe
    /// (Invariant D-3).
    /// </para>
    /// </summary>
    public async Task RebuildTierIndexAsync(CancellationToken ct = default)
    {
        _logger?.LogInformation("TierMigrationService: rebuilding tier index from object store");

        var tierConfigs = new (TierLevel Level, TierConfig Cfg)[]
        {
            (TierLevel.Warm, _config.Warm),
            (TierLevel.Cold, _config.Cold),
            (TierLevel.Archive, _config.Archive),
        };

        int rebuilt = 0;
        foreach (var (level, cfg) in tierConfigs)
        {
            if (cfg is null) continue;

            IReadOnlyList<BlobObjectInfo> objects;
            try
            {
                objects = await _objectStore.ListAsync(cfg.BucketName, cfg.KeyPrefix, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "TierMigrationService: failed to list objects in bucket {Bucket} for tier {Tier}",
                    cfg.BucketName, level);
                continue;
            }

            foreach (var obj in objects)
            {
                if (ct.IsCancellationRequested) break;

                // Reconstruct SegmentTierInfo from object metadata
                if (!obj.Metadata.TryGetValue("topic", out var topic)) continue;
                if (!obj.Metadata.TryGetValue("partition", out var partStr) || !int.TryParse(partStr, out var partition)) continue;

                // Extract segment ID from the key (last path element without extension)
                var segId = System.IO.Path.GetFileNameWithoutExtension(obj.Key);
                if (string.IsNullOrEmpty(segId)) continue;

                long.TryParse(obj.Metadata.GetValueOrDefault("startOffset", "0"), out var startOffset);
                long.TryParse(obj.Metadata.GetValueOrDefault("endOffset", "0"), out var endOffset);
                long.TryParse(obj.Metadata.GetValueOrDefault("originalSize", "0"), out var originalSize);
                var compressed = obj.Metadata.GetValueOrDefault("compressed", "false")
                    .Equals("true", StringComparison.OrdinalIgnoreCase);

                var indexKey = BuildTierIndexKey(topic, partition, segId);
                _tierIndex[indexKey] = new SegmentTierInfo
                {
                    Topic = topic,
                    Partition = partition,
                    SegmentId = segId,
                    StartOffset = startOffset,
                    EndOffset = endOffset,
                    OriginalSizeBytes = originalSize,
                    StoredSizeBytes = obj.SizeBytes,
                    CurrentTier = level,
                    CreatedAt = obj.LastModified,
                    TierLocation = $"{cfg.BucketName}/{obj.Key}",
                    IsCompressed = compressed,
                    Checksum = obj.Metadata.GetValueOrDefault("checksum", string.Empty),
                };
                rebuilt++;
            }
        }

        _logger?.LogInformation("TierMigrationService: tier index rebuilt with {Count} segments", rebuilt);
    }

    /// <summary>
    /// Evicts a segment from the in-memory tier index (R3-P4-03 Gap G-3).
    /// Called by <see cref="RetentionEnforcementService"/> after deleting a segment from
    /// the object store so the index stays consistent with durable state.
    /// </summary>
    /// <returns><c>true</c> if the segment was found and removed; <c>false</c> otherwise.</returns>
    public bool EvictSegment(string topic, int partition, string segmentId)
    {
        var key = BuildTierIndexKey(topic, partition, segmentId);
        return _tierIndex.TryRemove(key, out _);
    }

    private static string BuildObjectKey(SegmentTierInfo segment, TierConfig tierCfg)
    {
        var prefix = string.IsNullOrEmpty(tierCfg.KeyPrefix) ? "" : tierCfg.KeyPrefix.TrimEnd('/') + "/";
        return $"{prefix}{segment.Topic}/p{segment.Partition}/{segment.SegmentId}";
    }

    private static string BuildTierIndexKey(string topic, int partition, string segmentId)
        => $"{topic}/{partition}/{segmentId}";

    private static string ComputeSha256(byte[] data)
    {
        var hash = SHA256.HashData(data);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>Distribution snapshot for a topic.</summary>
    public sealed class TierDistribution
    {
        public string Topic { get; init; } = string.Empty;
        public int HotSegments { get; init; }
        public long HotSizeBytes { get; init; }
        public int WarmSegments { get; init; }
        public long WarmSizeBytes { get; init; }
        public int ColdSegments { get; init; }
        public long ColdSizeBytes { get; init; }
        public int ArchiveSegments { get; init; }
        public long ArchiveSizeBytes { get; init; }
    }
}
