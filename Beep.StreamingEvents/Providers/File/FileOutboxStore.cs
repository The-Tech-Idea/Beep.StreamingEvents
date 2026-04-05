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
    /// File-based <see cref="IOutboxStore"/> that persists outbox records as individual JSON files.
    /// Layout: <c>{dataDir}/outbox/{outbox_id}.json</c>
    /// </summary>
    public sealed class FileOutboxStore : IOutboxStore
    {
        private readonly string _dir;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileOutboxStore(BeepStreamConfigFile config)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "outbox");
            Directory.CreateDirectory(_dir);
        }

        public FileOutboxStore(string dataDir)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "outbox");
            Directory.CreateDirectory(_dir);
        }

        public async Task InsertAsync(OutboxRecord record, CancellationToken cancellationToken = default)
        {
            if (record is null) throw new ArgumentNullException(nameof(record));
            var path = FilePath(record.OutboxId);
            await AtomicWriteAsync(path, ToDoc(record), cancellationToken).ConfigureAwait(false);
        }

        public Task<IReadOnlyList<OutboxRecord>> FetchPendingAsync(int batchSize, CancellationToken cancellationToken = default)
        {
            var pending = EnumerateAll(cancellationToken)
                .Where(d => d.Status == "Pending")
                .OrderBy(d => d.CreatedAt)
                .Take(batchSize)
                .Select(FromDoc)
                .ToList();

            return Task.FromResult<IReadOnlyList<OutboxRecord>>(pending);
        }

        public async Task MarkDispatchedAsync(string outboxId, CancellationToken cancellationToken = default)
        {
            var path = FilePath(outboxId);
            var doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
            if (doc is null) return;
            doc.Status = "Dispatched";
            doc.DispatchedAt = DateTime.UtcNow;
            await AtomicWriteAsync(path, doc, cancellationToken).ConfigureAwait(false);
        }

        public async Task MarkFailedAsync(string outboxId, string reason, CancellationToken cancellationToken = default)
        {
            var path = FilePath(outboxId);
            var doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
            if (doc is null) return;
            doc.Status = "Failed";
            doc.FailedAt = DateTime.UtcNow;
            doc.FailureReason = reason;
            doc.AttemptCount++;
            await AtomicWriteAsync(path, doc, cancellationToken).ConfigureAwait(false);
        }

        public Task AbandonStaleAsync(TimeSpan maxAge, CancellationToken cancellationToken = default)
        {
            var cutoff = DateTime.UtcNow - maxAge;
            foreach (var doc in EnumerateAll(cancellationToken))
            {
                if (doc.Status == "Pending" && doc.CreatedAt < cutoff)
                {
                    doc.Status = "Abandoned";
                    var path = FilePath(doc.OutboxId);
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(doc, s_json);
                    File.WriteAllBytes(path, bytes);
                }
            }
            return Task.CompletedTask;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string FilePath(string outboxId) =>
            Path.Combine(_dir, $"{CrossPlatformPath.SanitizeName(outboxId)}.json");

        private IEnumerable<OutboxDoc> EnumerateAll(CancellationToken ct)
        {
            foreach (var file in Directory.EnumerateFiles(_dir, "*.json"))
            {
                ct.ThrowIfCancellationRequested();
                OutboxDoc doc = null;
                try { doc = JsonSerializer.Deserialize<OutboxDoc>(File.ReadAllText(file), s_json); }
                catch { /* corrupt file — skip */ }
                if (doc is not null) yield return doc;
            }
        }

        private static async Task<OutboxDoc> ReadDocAsync(string path, CancellationToken ct)
        {
            if (!File.Exists(path)) return null;
            try
            {
                var bytes = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
                return JsonSerializer.Deserialize<OutboxDoc>(bytes, s_json);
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

        private static OutboxDoc ToDoc(OutboxRecord r) => new()
        {
            OutboxId = r.OutboxId,
            IdempotencyKey = r.IdempotencyKey,
            Topic = r.Topic,
            EventType = r.EventType,
            EventId = r.EventId,
            PayloadBytesBase64 = r.PayloadBytes is not null ? Convert.ToBase64String(r.PayloadBytes) : null,
            ContentType = r.ContentType ?? "application/json",
            PartitionKey = r.PartitionKey,
            CorrelationId = r.CorrelationId,
            Status = r.Status ?? "Pending",
            CreatedAt = r.CreatedAt,
            DispatchedAt = r.DispatchedAt,
            FailedAt = r.FailedAt,
            FailureReason = r.FailureReason,
            AttemptCount = r.AttemptCount
        };

        private static OutboxRecord FromDoc(OutboxDoc d) => new()
        {
            OutboxId = d.OutboxId,
            IdempotencyKey = d.IdempotencyKey,
            Topic = d.Topic,
            EventType = d.EventType,
            EventId = d.EventId,
            PayloadBytes = !string.IsNullOrEmpty(d.PayloadBytesBase64) ? Convert.FromBase64String(d.PayloadBytesBase64) : null,
            ContentType = d.ContentType,
            PartitionKey = d.PartitionKey,
            CorrelationId = d.CorrelationId,
            Status = d.Status,
            CreatedAt = d.CreatedAt,
            DispatchedAt = d.DispatchedAt,
            FailedAt = d.FailedAt,
            FailureReason = d.FailureReason,
            AttemptCount = d.AttemptCount
        };

        private sealed class OutboxDoc
        {
            public string OutboxId { get; set; }
            public string IdempotencyKey { get; set; }
            public string Topic { get; set; }
            public string EventType { get; set; }
            public string EventId { get; set; }
            public string PayloadBytesBase64 { get; set; }
            public string ContentType { get; set; }
            public string PartitionKey { get; set; }
            public string CorrelationId { get; set; }
            public string Status { get; set; }
            public DateTime CreatedAt { get; set; }
            public DateTime? DispatchedAt { get; set; }
            public DateTime? FailedAt { get; set; }
            public string FailureReason { get; set; }
            public int AttemptCount { get; set; }
        }
    }
}
