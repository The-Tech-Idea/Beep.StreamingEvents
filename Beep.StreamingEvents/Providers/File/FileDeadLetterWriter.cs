using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="IDeadLetterWriter"/> that persists dead-letter records as individual JSON files.
    /// Layout: <c>{dataDir}/dead_letters/{dead_letter_id}.json</c>
    /// </summary>
    public sealed class FileDeadLetterWriter : IDeadLetterWriter
    {
        private readonly string _dir;
        private readonly ILogger<FileDeadLetterWriter>? _logger;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileDeadLetterWriter(BeepStreamConfigFile config, ILogger<FileDeadLetterWriter>? logger = null)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "dead_letters");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        public FileDeadLetterWriter(string dataDir, ILogger<FileDeadLetterWriter>? logger = null)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "dead_letters");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        public async Task WriteAsync(DeadLetterRecord record, CancellationToken cancellationToken = default)
        {
            if (record is null) throw new ArgumentNullException(nameof(record));
            var path = FilePath(record.DeadLetterId);
            await FileJsonDocumentStore.WriteAtomicAsync(path, ToDoc(record), s_json, cancellationToken).ConfigureAwait(false);
        }

        public Task<IReadOnlyList<DeadLetterRecord>> QueryAsync(string topic, int maxRecords = 100, CancellationToken cancellationToken = default)
        {
            var result = new List<DeadLetterRecord>(maxRecords);
            foreach (var entry in EnumerateAll(cancellationToken, "query"))
            {
                if (!string.IsNullOrEmpty(topic) && !string.Equals(entry.Doc.OriginalTopic, topic, StringComparison.Ordinal))
                    continue;

                var record = TryToRecord(entry.Doc, entry.Path, "query");
                if (record is null)
                    continue;

                result.Add(record);
                if (result.Count >= maxRecords)
                    break;
            }

            return Task.FromResult<IReadOnlyList<DeadLetterRecord>>(result);
        }

        public async Task ReplayAsync(string deadLetterId, CancellationToken cancellationToken = default)
        {
            var path = FilePath(deadLetterId);
            var doc = await ReadDocAsync(path, cancellationToken, "replay").ConfigureAwait(false);
            if (doc is null) return;
            doc.Status = "Replayed";
            await FileJsonDocumentStore.WriteAtomicAsync(path, doc, s_json, cancellationToken).ConfigureAwait(false);
        }

        public async Task DiscardAsync(string deadLetterId, CancellationToken cancellationToken = default)
        {
            var path = FilePath(deadLetterId);
            var doc = await ReadDocAsync(path, cancellationToken, "discard").ConfigureAwait(false);
            if (doc is null) return;
            doc.Status = "Discarded";
            await FileJsonDocumentStore.WriteAtomicAsync(path, doc, s_json, cancellationToken).ConfigureAwait(false);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string FilePath(string id) =>
            Path.Combine(_dir, $"{CrossPlatformPath.SanitizeName(id)}.json");

        private IEnumerable<(DeadLetterDoc Doc, string Path)> EnumerateAll(CancellationToken ct, string operation)
        {
            foreach (var file in Directory.EnumerateFiles(_dir, "*.json"))
            {
                ct.ThrowIfCancellationRequested();
                DeadLetterDoc doc = null;
                try { doc = FileJsonDocumentStore.Read<DeadLetterDoc>(file, s_json, ct); }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "Dead-letter store {Operation} skipped corrupt dead-letter document at {DeadLetterPath}",
                        operation,
                        file);
                }

                if (doc is not null)
                    yield return (doc, file);
            }
        }

        private async Task<DeadLetterDoc> ReadDocAsync(string path, CancellationToken ct, string operation)
        {
            if (!File.Exists(path)) return null;
            try
            {
                return await FileJsonDocumentStore.ReadAsync<DeadLetterDoc>(path, s_json, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Dead-letter store {Operation} skipped corrupt dead-letter document at {DeadLetterPath}",
                    operation,
                    path);
                return null;
            }
        }

        private DeadLetterRecord TryToRecord(DeadLetterDoc doc, string path, string operation)
        {
            try
            {
                return FromDoc(doc);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Dead-letter store {Operation} skipped corrupt dead-letter record at {DeadLetterPath}",
                    operation,
                    path);
                return null;
            }
        }

        private static DeadLetterDoc ToDoc(DeadLetterRecord r) => new()
        {
            DeadLetterId = r.DeadLetterId,
            OriginalEventId = r.OriginalEventId,
            OriginalTopic = r.OriginalTopic,
            DeadLetterTopic = r.DeadLetterTopic,
            ConsumerGroup = r.ConsumerGroup,
            FailureReason = r.FailureReason,
            FailureCategory = r.FailureCategory,
            AttemptCount = r.AttemptCount,
            FirstFailedAt = r.FirstFailedAt,
            DeadLetteredAt = r.DeadLetteredAt,
            OriginalPayloadBase64 = r.OriginalPayloadBytes is not null ? Convert.ToBase64String(r.OriginalPayloadBytes) : null,
            OriginalHeadersJson = r.OriginalHeaders is { Count: > 0 }
                ? JsonSerializer.Serialize(r.OriginalHeaders)
                : null,
            Status = r.Status ?? "Quarantined"
        };

        private static DeadLetterRecord FromDoc(DeadLetterDoc d) => new()
        {
            DeadLetterId = d.DeadLetterId,
            OriginalEventId = d.OriginalEventId,
            OriginalTopic = d.OriginalTopic,
            DeadLetterTopic = d.DeadLetterTopic,
            ConsumerGroup = d.ConsumerGroup,
            FailureReason = d.FailureReason,
            FailureCategory = d.FailureCategory,
            AttemptCount = d.AttemptCount,
            FirstFailedAt = d.FirstFailedAt,
            DeadLetteredAt = d.DeadLetteredAt,
            OriginalPayloadBytes = !string.IsNullOrEmpty(d.OriginalPayloadBase64) ? Convert.FromBase64String(d.OriginalPayloadBase64) : null,
            OriginalHeaders = !string.IsNullOrEmpty(d.OriginalHeadersJson)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(d.OriginalHeadersJson)
                : null,
            Status = d.Status
        };

    }
}
