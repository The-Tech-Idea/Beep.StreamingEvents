using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Exports all topics, messages and consumer offsets from a storage provider to a
/// gzip-compressed NDJSON archive.
/// </summary>
public sealed class StorageBackupService
{
    private const int ReadBatchSize = 500;
    private readonly ILogger<StorageBackupService>? _logger;

    public StorageBackupService(ILogger<StorageBackupService>? logger = null)
    {
        _logger = logger;
    }

    public record BackupStats(
        int    TopicCount,
        long   MessageCount,
        long   OffsetCount,
        long   SizeBytes,
        TimeSpan Elapsed);

    // ─────────────────────────────────────────────────────────────────────────

    public async Task<BackupStats> BackupAsync(
        IStreamStorageProvider storage,
        string                 outputPath,
        IProgress<string>?     progress  = null,
        CancellationToken      ct        = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? ".");

        long messageCount = 0;
        long offsetCount  = 0;

        await using var fs  = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        await using var gz  = new GZipStream(fs, CompressionLevel.Optimal);
        await using var sw2 = new StreamWriter(gz, new UTF8Encoding(false));

        // ── Manifest ────────────────────────────────────────────────────────
        var manifest = new
        {
            type = "manifest",
            data = new
            {
                schemaVersion = 1,
                timestamp     = DateTime.UtcNow.ToString("O"),
            }
        };
        await WriteLineAsync(sw2, manifest, ct).ConfigureAwait(false);

        // ── Topics + Messages ────────────────────────────────────────────────
        var topics = await storage.ListTopicsAsync(ct);
        foreach (var topic in topics)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"Backing up topic: {topic}");

            var meta = await storage.GetTopicMetadataAsync(topic, ct);

            // topic descriptor
            await WriteLineAsync(sw2, new
            {
                type = "topic",
                data = new
                {
                    name           = topic,
                    partitionCount = meta.PartitionCount,
                    retentionMs    = (long?)null   // not stored in metadata
                }
            }, ct).ConfigureAwait(false);

            for (int p = 0; p < meta.PartitionCount; p++)
            {
                long earliest = await storage.GetEarliestOffsetAsync(topic, p, ct);
                if (earliest < 0) earliest = 0;
                long offset = earliest;

                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    var batch = await storage.ReadAsync(topic, p, offset, ReadBatchSize, ct);
                    if (batch.Count == 0) break;

                    foreach (var msg in batch)
                    {
                        await WriteLineAsync(sw2, new
                        {
                            type = "message",
                            data = new
                            {
                                topic,
                                partition  = p,
                                offset     = msg.Offset,
                                key        = msg.Key,
                                value      = msg.Value != null ? Convert.ToBase64String(msg.Value) : null,
                                headers    = msg.Headers,
                                timestamp  = msg.Timestamp.ToString("O"),
                                eventType  = msg.EventType,
                                eventId    = msg.EventId
                            }
                        }, ct).ConfigureAwait(false);
                        messageCount++;
                    }

                    offset = batch[^1].Offset + 1;
                }
            }
        }

        // ── Consumer offsets ─────────────────────────────────────────────────
        try
        {
            var offsets = await storage.ListConsumerGroupOffsetsAsync("", ct);
            foreach (var o in offsets)
            {
                await WriteLineAsync(sw2, new
                {
                    type = "consumer_offset",
                    data = new
                    {
                        consumerGroup   = o.ConsumerGroup,
                        topic           = o.Topic,
                        partition       = o.Partition,
                        committedOffset = o.CommittedOffset
                    }
                }, ct).ConfigureAwait(false);
                offsetCount++;
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex,
                "Storage backup skipped consumer offset export because {Provider} does not support wildcard consumer-group listing",
                storage.ProviderName);
        }

        await sw2.FlushAsync(ct).ConfigureAwait(false);
        await gz.FlushAsync(ct).ConfigureAwait(false);
        await fs.FlushAsync(ct).ConfigureAwait(false);

        long sizeBytes = fs.Length;
        return new BackupStats(topics.Count, messageCount, offsetCount, sizeBytes, sw.Elapsed);
    }

    private static async Task WriteLineAsync(StreamWriter w, object obj, CancellationToken ct)
    {
        var line = JsonSerializer.Serialize(obj);
        await w.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
    }
}