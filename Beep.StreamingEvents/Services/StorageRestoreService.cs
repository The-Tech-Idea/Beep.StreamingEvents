using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Imports topics, messages and consumer offsets from a gzip-compressed NDJSON archive
/// written by <see cref="StorageBackupService"/>.
/// </summary>
public sealed class StorageRestoreService
{
    public record RestoreStats(
        int    TopicsRestored,
        long   MessagesRestored,
        long   OffsetsRestored,
        bool   DryRun,
        TimeSpan Elapsed);

    // ─────────────────────────────────────────────────────────────────────────

    public async Task<RestoreStats> RestoreAsync(
        IStreamStorageProvider  storage,
        string                  inputPath,
        bool                    dryRun     = false,
        bool                    overwrite  = false,
        IReadOnlyList<string>?  onlyTopics = null,
        IProgress<string>?      progress   = null,
        CancellationToken       ct         = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();

        if (!File.Exists(inputPath))
            throw new FileNotFoundException($"Backup file not found: {inputPath}");

        if (!dryRun)
            await storage.InitializeAsync(ct).ConfigureAwait(false);

        long topicsRestored   = 0;
        long messagesRestored = 0;
        long offsetsRestored  = 0;

        await using var fs = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var sr       = new System.IO.StreamReader(gz, System.Text.Encoding.UTF8);

        string? line;
        while ((line = await sr.ReadLineAsync(ct)) != null)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line)) continue;

            using var doc = JsonDocument.Parse(line);
            var root  = doc.RootElement;
            var type  = root.GetProperty("type").GetString() ?? "";
            var data  = root.GetProperty("data");

            switch (type)
            {
                case "manifest":
                    if (data.TryGetProperty("schemaVersion", out var sv) && sv.GetInt32() > 1)
                        throw new InvalidDataException($"Unsupported backup schema version: {sv.GetInt32()}");
                    break;

                case "topic":
                {
                    var topicName      = data.GetProperty("name").GetString()!;
                    var partitionCount = data.GetProperty("partitionCount").GetInt32();

                    if (!ShouldInclude(topicName, onlyTopics)) break;

                    progress?.Report($"Restoring topic: {topicName}");

                    if (!dryRun)
                    {
                        bool exists = await storage.TopicExistsAsync(topicName, ct);
                        if (exists && overwrite)
                        {
                            await storage.DeleteTopicAsync(topicName, ct).ConfigureAwait(false);
                            exists = false;
                        }
                        if (!exists)
                        {
                            await storage.CreateTopicAsync(topicName, partitionCount, new TopicStorageConfig(), ct).ConfigureAwait(false);
                        }
                    }
                    topicsRestored++;
                    break;
                }

                case "message":
                {
                    var topicName = data.GetProperty("topic").GetString()!;
                    if (!ShouldInclude(topicName, onlyTopics)) break;

                    var partition = data.GetProperty("partition").GetInt32();
                    var valueB64  = data.TryGetProperty("value", out var vp) && vp.ValueKind != JsonValueKind.Null
                                    ? vp.GetString()
                                    : null;

                    var headers = new Dictionary<string, string>();
                    if (data.TryGetProperty("headers", out var hp) && hp.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var h in hp.EnumerateObject())
                            headers[h.Name] = h.Value.GetString() ?? "";
                    }

                    var msg = new StoredMessage
                    {
                        Key       = data.TryGetProperty("key",       out var kp) ? kp.GetString() ?? "" : "",
                        Value     = valueB64 != null ? Convert.FromBase64String(valueB64) : Array.Empty<byte>(),
                        Headers   = headers,
                        Timestamp = data.TryGetProperty("timestamp", out var tp)
                                    ? DateTime.Parse(tp.GetString()!) : DateTime.UtcNow,
                        EventType = data.TryGetProperty("eventType", out var et) ? et.GetString() ?? "" : "",
                        EventId   = data.TryGetProperty("eventId",   out var ei) ? ei.GetString() ?? "" : "",
                    };

                    if (!dryRun)
                    {
                        await storage.AppendAsync(topicName, partition, msg, ct).ConfigureAwait(false);
                    }
                    messagesRestored++;
                    break;
                }

                case "consumer_offset":
                {
                    if (dryRun) { offsetsRestored++; break; }

                    var group     = data.GetProperty("consumerGroup").GetString()!;
                    var topicName = data.GetProperty("topic").GetString()!;
                    var partition = data.GetProperty("partition").GetInt32();
                    var offset    = data.GetProperty("committedOffset").GetInt64();

                    if (!ShouldInclude(topicName, onlyTopics)) break;

                    await storage.CommitOffsetAsync(group, topicName, partition, offset, ct).ConfigureAwait(false);
                    offsetsRestored++;
                    break;
                }
            }
        }

        return new RestoreStats((int)topicsRestored, messagesRestored, offsetsRestored, dryRun, sw.Elapsed);
    }

    private static bool ShouldInclude(string topic, IReadOnlyList<string>? filter) =>
        filter is not { Count: > 0 } ||
        filter.Contains(topic, StringComparer.OrdinalIgnoreCase);
}