using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="IDeadLetterWriter"/> that persists dead-letter records as individual JSON files.
    /// Layout: <c>{dataDir}/dead_letters/{dead_letter_id}.json</c>
    /// </summary>
    public sealed class FileDeadLetterWriter : IDeadLetterWriter
    {
        private readonly string _dir;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileDeadLetterWriter(BeepStreamConfigFile config)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "dead_letters");
            Directory.CreateDirectory(_dir);
        }

        public FileDeadLetterWriter(string dataDir)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "dead_letters");
            Directory.CreateDirectory(_dir);
        }

        public async Task WriteAsync(DeadLetterRecord record, CancellationToken cancellationToken = default)
        {
            if (record is null) throw new ArgumentNullException(nameof(record));
            var path = FilePath(record.DeadLetterId);
            await AtomicWriteAsync(path, ToDoc(record), cancellationToken).ConfigureAwait(false);
        }

        public Task<IReadOnlyList<DeadLetterRecord>> QueryAsync(string topic, int maxRecords = 100, CancellationToken cancellationToken = default)
        {
            var docs = EnumerateAll(cancellationToken);
            if (!string.IsNullOrEmpty(topic))
                docs = docs.Where(d => d.OriginalTopic == topic);

            IReadOnlyList<DeadLetterRecord> result = docs.Take(maxRecords).Select(FromDoc).ToList();
            return Task.FromResult(result);
        }

        public async Task ReplayAsync(string deadLetterId, CancellationToken cancellationToken = default)
        {
            var path = FilePath(deadLetterId);
            var doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
            if (doc is null) return;
            doc.Status = "Replayed";
            await AtomicWriteAsync(path, doc, cancellationToken).ConfigureAwait(false);
        }

        public async Task DiscardAsync(string deadLetterId, CancellationToken cancellationToken = default)
        {
            var path = FilePath(deadLetterId);
            var doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
            if (doc is null) return;
            doc.Status = "Discarded";
            await AtomicWriteAsync(path, doc, cancellationToken).ConfigureAwait(false);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string FilePath(string id) =>
            Path.Combine(_dir, $"{CrossPlatformPath.SanitizeName(id)}.json");

        private IEnumerable<DeadLetterDoc> EnumerateAll(CancellationToken ct)
        {
            foreach (var file in Directory.EnumerateFiles(_dir, "*.json"))
            {
                ct.ThrowIfCancellationRequested();
                DeadLetterDoc doc = null;
                try { doc = JsonSerializer.Deserialize<DeadLetterDoc>(File.ReadAllText(file), s_json); }
                catch { /* corrupt file — skip */ }
                if (doc is not null) yield return doc;
            }
        }

        private static async Task<DeadLetterDoc> ReadDocAsync(string path, CancellationToken ct)
        {
            if (!File.Exists(path)) return null;
            try
            {
                var bytes = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
                return JsonSerializer.Deserialize<DeadLetterDoc>(bytes, s_json);
            }
            catch { return null; }
        }

        private static async Task AtomicWriteAsync<T>(string path, T value, CancellationToken ct)
        {
            var tmp = path + ".tmp";
            var bytes = JsonSerializer.SerializeToUtf8Bytes(value, s_json);
            await File.WriteAllBytesAsync(tmp, bytes, ct).ConfigureAwait(false);
            File.Move(tmp, path, overwrite: true);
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

        private sealed class DeadLetterDoc
        {
            public string DeadLetterId { get; set; }
            public string OriginalEventId { get; set; }
            public string OriginalTopic { get; set; }
            public string DeadLetterTopic { get; set; }
            public string ConsumerGroup { get; set; }
            public string FailureReason { get; set; }
            public string FailureCategory { get; set; }
            public int AttemptCount { get; set; }
            public DateTime FirstFailedAt { get; set; }
            public DateTime DeadLetteredAt { get; set; }
            public string OriginalPayloadBase64 { get; set; }
            public string OriginalHeadersJson { get; set; }
            public string Status { get; set; }
        }
    }
}
