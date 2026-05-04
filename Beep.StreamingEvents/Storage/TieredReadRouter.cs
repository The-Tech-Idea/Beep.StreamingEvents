using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Models;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Storage;

/// <summary>
/// Decorates an <see cref="IStreamStorageProvider"/> to transparently route reads
/// to the correct storage tier (hot, warm, cold, archive).
/// All writes go to the hot tier. Reads check the tier index first and fall back to the hot tier.
/// </summary>
public sealed class TieredReadRouter : IStreamStorageProvider
{
    private readonly IStreamStorageProvider _hotProvider;
    private readonly ITierMigrationService _migrationService;
    private readonly ILogger<TieredReadRouter> _logger;
    private readonly bool _usesProviderSegmentCatalog;

    public TieredReadRouter(
        IStreamStorageProvider hotProvider,
        ITierMigrationService migrationService,
        ILogger<TieredReadRouter> logger = null)
    {
        _hotProvider = hotProvider ?? throw new ArgumentNullException(nameof(hotProvider));
        _migrationService = migrationService ?? throw new ArgumentNullException(nameof(migrationService));
        _logger = logger;
        _usesProviderSegmentCatalog = hotProvider is IHotSegmentCatalog;
    }

    // ── Properties (delegate to hot) ────────────────────────────────────

    public string ProviderName => _hotProvider.ProviderName;

    public bool SupportsPersistence => _hotProvider.SupportsPersistence;

    public IStreamStorageProvider HotProvider => _hotProvider;

    // ── Lifecycle ───────────────────────────────────────────────────────

    public Task InitializeAsync(CancellationToken cancellationToken = default)
        => _hotProvider.InitializeAsync(cancellationToken);

    public ValueTask DisposeAsync()
        => _hotProvider.DisposeAsync();

    // ── Topic management (delegate to hot) ──────────────────────────────

    public Task CreateTopicAsync(string topic, int partitionCount, TopicStorageConfig config, CancellationToken ct = default)
        => _hotProvider.CreateTopicAsync(topic, partitionCount, config, ct);

    public Task DeleteTopicAsync(string topic, CancellationToken ct = default)
        => _hotProvider.DeleteTopicAsync(topic, ct);

    public Task<IReadOnlyList<string>> ListTopicsAsync(CancellationToken ct = default)
        => _hotProvider.ListTopicsAsync(ct);

    public Task<StoredTopicMetadata> GetTopicMetadataAsync(string topic, CancellationToken ct = default)
        => _hotProvider.GetTopicMetadataAsync(topic, ct);

    public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default)
        => _hotProvider.TopicExistsAsync(topic, cancellationToken);

    // ── Writes (always hot) ─────────────────────────────────────────────

    public async Task<long> AppendAsync(string topic, int partition, StoredMessage message, CancellationToken ct = default)
    {
        var offset = await _hotProvider.AppendAsync(topic, partition, message, ct).ConfigureAwait(false);
        if (!_usesProviderSegmentCatalog)
            RegisterHotSegment(topic, partition, offset, message);
        return offset;
    }

    public async Task<long> AppendBatchAsync(string topic, int partition, IReadOnlyList<StoredMessage> messages, CancellationToken ct = default)
    {
        var lastOffset = await _hotProvider.AppendBatchAsync(topic, partition, messages, ct).ConfigureAwait(false);

        if (messages is { Count: > 0 })
        {
            var currentOffset = lastOffset - messages.Count + 1;
            foreach (var message in messages)
            {
                if (!_usesProviderSegmentCatalog)
                    RegisterHotSegment(topic, partition, currentOffset, message);
                currentOffset++;
            }
        }

        return lastOffset;
    }

    // ── Reads (tier-aware) ──────────────────────────────────────────────

    public async Task<IReadOnlyList<StoredMessage>> ReadAsync(
        string topic, int partition, long fromOffset, int maxCount, CancellationToken ct = default)
    {
        // First, try the hot tier
        var hotMessages = await _hotProvider.ReadAsync(topic, partition, fromOffset, maxCount, ct)
            .ConfigureAwait(false);

        if (hotMessages is { Count: > 0 })
            return hotMessages;

        // If hot returned nothing, check tier index for non-hot segments covering this offset
        var segment = FindTieredSegment(topic, partition, fromOffset);
        if (segment is null)
            return hotMessages ?? (IReadOnlyList<StoredMessage>)[];

        try
        {
            _logger?.LogDebug(
                "Reading from {Tier} tier for {Topic}/p{Partition} offset {Offset}",
                segment.CurrentTier, topic, partition, fromOffset);

            return await _migrationService.ReadFromTierAsync(segment, fromOffset, maxCount, ct)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex,
                "Failed to read from {Tier} tier for {Topic}/p{Partition}, falling back to empty",
                segment.CurrentTier, topic, partition);
            return [];
        }
    }

    // ── Offsets ──────────────────────────────────────────────────────────

    public Task<long> GetLatestOffsetAsync(string topic, int partition, CancellationToken ct = default)
        => _hotProvider.GetLatestOffsetAsync(topic, partition, ct);

    public async Task<long> GetEarliestOffsetAsync(string topic, int partition, CancellationToken ct = default)
    {
        // Check if there are tiered segments with earlier offsets
        var tieredSegments = _migrationService.TierIndex.Values
            .Where(s => s.Topic == topic && s.Partition == partition && s.CurrentTier != TierLevel.Hot)
            .OrderBy(s => s.StartOffset)
            .ToList();

        if (tieredSegments.Count > 0)
            return tieredSegments[0].StartOffset;

        return await _hotProvider.GetEarliestOffsetAsync(topic, partition, ct).ConfigureAwait(false);
    }

    // ── Consumer group offsets (delegate to hot) ─────────────────────────

    public Task CommitOffsetAsync(string consumerGroup, string topic, int partition, long offset, CancellationToken ct = default)
        => _hotProvider.CommitOffsetAsync(consumerGroup, topic, partition, offset, ct);

    public Task<long> GetCommittedOffsetAsync(string consumerGroup, string topic, int partition, CancellationToken ct = default)
        => _hotProvider.GetCommittedOffsetAsync(consumerGroup, topic, partition, ct);

    public Task<IReadOnlyList<ConsumerGroupOffsetInfo>> ListConsumerGroupOffsetsAsync(string consumerGroup, CancellationToken ct = default)
        => _hotProvider.ListConsumerGroupOffsetsAsync(consumerGroup, ct);

    // ── Retention (delegate to hot) ─────────────────────────────────────

    public Task ApplyRetentionAsync(string topic, CancellationToken ct = default)
        => _hotProvider.ApplyRetentionAsync(topic, ct);

    // ── Helpers ──────────────────────────────────────────────────────────

    private SegmentTierInfo FindTieredSegment(string topic, int partition, long offset)
    {
        return _migrationService.TierIndex.Values
            .Where(s => s.Topic == topic && s.Partition == partition
                        && s.CurrentTier != TierLevel.Hot
                        && s.StartOffset <= offset && s.EndOffset >= offset)
            .OrderByDescending(s => s.CurrentTier) // prefer coldest tier if overlapping
            .FirstOrDefault();
    }

    private void RegisterHotSegment(string topic, int partition, long offset, StoredMessage message)
    {
        _migrationService.RegisterHotSegment(
            topic,
            partition,
            BuildSegmentId(partition, offset),
            offset,
            offset,
            EstimateMessageSize(message),
            ToCreatedAt(message));
    }

    private static string BuildSegmentId(int partition, long offset) => $"p{partition}-o{offset}";

    private static DateTimeOffset ToCreatedAt(StoredMessage message)
    {
        if (message.Timestamp == default)
            return DateTimeOffset.UtcNow;

        var timestamp = message.Timestamp.Kind switch
        {
            DateTimeKind.Unspecified => DateTime.SpecifyKind(message.Timestamp, DateTimeKind.Utc),
            DateTimeKind.Utc => message.Timestamp,
            _ => message.Timestamp.ToUniversalTime(),
        };

        return new DateTimeOffset(timestamp);
    }

    private static long EstimateMessageSize(StoredMessage message)
    {
        long size = message.Value?.Length ?? 0;
        size += Utf8ByteCount(message.Key);
        size += Utf8ByteCount(message.EventType);
        size += Utf8ByteCount(message.EventId);
        size += sizeof(long);

        if (message.Headers is not null)
        {
            foreach (var header in message.Headers)
            {
                size += Utf8ByteCount(header.Key);
                size += Utf8ByteCount(header.Value);
            }
        }

        return size;
    }

    private static int Utf8ByteCount(string? value) => string.IsNullOrEmpty(value)
        ? 0
        : Encoding.UTF8.GetByteCount(value);
}
