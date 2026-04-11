using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Copies topics, messages and consumer offsets from one storage provider to another.
/// </summary>
public sealed class StorageMigrationService
{
    private const int DefaultBatchSize = 500;
    private readonly ILogger<StorageMigrationService>? _logger;

    public StorageMigrationService(ILogger<StorageMigrationService>? logger = null)
    {
        _logger = logger;
    }

    public record MigrationStats(
        int  TopicsCopied,
        long MessagesCopied,
        long OffsetsCopied,
        bool Verified,
        TimeSpan Elapsed);

    public record MigrationProgress(
        string CurrentTopic,
        int    TopicIndex,
        int    TotalTopics,
        long   MessagesCopied,
        string Phase);

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Copy a set of topics (all partitions, all messages, consumer offsets) from
    /// <paramref name="source"/> to <paramref name="dest"/>.
    /// </summary>
    public async Task<MigrationStats> CopyAsync(
        IStreamStorageProvider        source,
        IStreamStorageProvider        dest,
        IReadOnlyList<string>?        topics         = null,
        int                           batchSize      = DefaultBatchSize,
        bool                          verify         = false,
        string?                       checkpointPath = null,
        IProgress<MigrationProgress>? progress       = null,
        CancellationToken             ct             = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();

        // ── 1. Connect / initialise destination ─────────────────────────────
        await dest.InitializeAsync(ct).ConfigureAwait(false);

        // ── 2. List topics to copy ───────────────────────────────────────────
        var allTopics = await source.ListTopicsAsync(ct);
        var topicList = topics is { Count: > 0 }
            ? allTopics.Where(t => topics.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList()
            : allTopics.ToList();

        // Load checkpoint if resuming
        var checkpoint = await LoadCheckpointAsync(checkpointPath, ct).ConfigureAwait(false);

        long totalMessages = 0;
        int  topicIndex    = 0;

        foreach (var topic in topicList)
        {
            ct.ThrowIfCancellationRequested();
            topicIndex++;

            progress?.Report(new MigrationProgress(topic, topicIndex, topicList.Count, totalMessages, "copy"));

            var meta = await source.GetTopicMetadataAsync(topic, ct);
            var partitions = meta.PartitionCount;

            // Create topic on dest (idempotent)
            if (!await dest.TopicExistsAsync(topic, ct))
            {
                await dest.CreateTopicAsync(topic, partitions, new TopicStorageConfig(), ct).ConfigureAwait(false);
            }

            // Determine resume offset from checkpoint
            int startPartition = 0;
            long startOffset   = 0;
            if (checkpoint != null && checkpoint.LastTopic == topic)
            {
                startPartition = checkpoint.LastPartition;
                startOffset    = checkpoint.LastOffset + 1;
            }
            else if (checkpoint != null &&
                     topicList.IndexOf(topic) <= topicList.IndexOf(checkpoint.LastTopic))
            {
                // already done
                continue;
            }

            for (int p = startPartition; p < partitions; p++)
            {
                long offset   = (p == startPartition) ? startOffset : 0;
                long earliest = await source.GetEarliestOffsetAsync(topic, p, ct);
                if (earliest < 0) earliest = 0;
                if (offset < earliest) offset = earliest;

                while (true)
                {
                    ct.ThrowIfCancellationRequested();

                    var batch = await source.ReadAsync(topic, p, offset, batchSize, ct);
                    if (batch.Count == 0) break;

                    await dest.AppendBatchAsync(topic, p, batch, ct).ConfigureAwait(false);
                    totalMessages += batch.Count;
                    offset         = batch[^1].Offset + 1;

                    // Save checkpoint every batch
                    await SaveCheckpointAsync(checkpointPath,
                        new MigrationCheckpoint(topic, p, batch[^1].Offset), ct).ConfigureAwait(false);
                }
            }
        }

        // ── 3. Copy consumer group offsets ───────────────────────────────────
        long offsetsCopied = await CopyOffsetsAsync(source, dest, topicList, ct).ConfigureAwait(false);

        // ── 4. Optional verification ─────────────────────────────────────────
        bool verificationPassed = false;
        if (verify)
        {
            verificationPassed = await VerifyAsync(source, dest, topicList, ct);
        }

        // Remove checkpoint on success
        if (checkpointPath != null && File.Exists(checkpointPath))
            File.Delete(checkpointPath);

        return new MigrationStats(topicList.Count, totalMessages, offsetsCopied, verificationPassed, sw.Elapsed);
    }

    // ─────────────────────────────────────────────────────────────────────────

    public async Task<bool> VerifyAsync(
        IStreamStorageProvider source,
        IStreamStorageProvider dest,
        IReadOnlyList<string>? topics = null,
        CancellationToken      ct     = default)
    {
        var srcTopics  = await source.ListTopicsAsync(ct);
        var destTopics = await dest.ListTopicsAsync(ct);

        var topicList = topics is { Count: > 0 }
            ? srcTopics.Where(t => topics.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList()
            : srcTopics.ToList();

        foreach (var topic in topicList)
        {
            if (!destTopics.Contains(topic)) return false;

            var srcMeta  = await source.GetTopicMetadataAsync(topic, ct);
            var destMeta = await dest.GetTopicMetadataAsync(topic, ct);

            if (srcMeta.PartitionCount != destMeta.PartitionCount) return false;

            for (int p = 0; p < srcMeta.PartitionCount; p++)
            {
                var srcLatest  = await source.GetLatestOffsetAsync(topic, p, ct);
                var destLatest = await dest.GetLatestOffsetAsync(topic, p, ct);
                if (srcLatest != destLatest) return false;
            }
        }

        return true;
    }

    // ─────────────────────────────────────────────────────────────────────────

    private async Task<long> CopyOffsetsAsync(
        IStreamStorageProvider source,
        IStreamStorageProvider dest,
        IReadOnlyList<string>  topics,
        CancellationToken      ct)
    {
        long count = 0;
        try
        {
            // Most InMemory providers return all entries when group = "".
            var offsets = await source.ListConsumerGroupOffsetsAsync("", ct);
            foreach (var o in offsets)
            {
                if (!topics.Contains(o.Topic, StringComparer.OrdinalIgnoreCase)) continue;
                await dest.CommitOffsetAsync(o.ConsumerGroup, o.Topic, o.Partition, o.CommittedOffset, ct).ConfigureAwait(false);
                count++;
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex,
                "Storage migration skipped consumer offset copy because provider {ProviderName} does not support wildcard group listing",
                source.ProviderName);
        }

        return count;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Checkpoint helpers

    private record MigrationCheckpoint(string LastTopic, int LastPartition, long LastOffset);

    private async Task<MigrationCheckpoint?> LoadCheckpointAsync(string? path, CancellationToken ct)
    {
        if (path == null || !File.Exists(path)) return null;
        try
        {
            var json = await File.ReadAllTextAsync(path, ct);
            return JsonSerializer.Deserialize<MigrationCheckpoint>(json);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex,
                "Storage migration ignored unreadable checkpoint file at {CheckpointPath}",
                path);
            return null;
        }
    }

    private async Task SaveCheckpointAsync(string? path, MigrationCheckpoint cp, CancellationToken ct)
    {
        if (path == null) return;
        try
        {
            var json = JsonSerializer.Serialize(cp);
            await File.WriteAllTextAsync(path, json, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex,
                "Storage migration could not persist checkpoint to {CheckpointPath}; continuing without resumable checkpointing",
                path);
        }
    }
}