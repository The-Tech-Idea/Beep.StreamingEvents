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
    /// File-based <see cref="IOutboxStore"/> that persists outbox records as individual JSON files.
    /// Layout: <c>{dataDir}/outbox/{outbox_id}.json</c>
    /// </summary>
    public sealed class FileOutboxStore : IOutboxStore
    {
        private readonly string _dir;
        private readonly ILogger<FileOutboxStore>? _logger;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileOutboxStore(BeepStreamConfigFile config, ILogger<FileOutboxStore>? logger = null)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "outbox");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        public FileOutboxStore(string dataDir, ILogger<FileOutboxStore>? logger = null)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "outbox");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        public async Task InsertAsync(OutboxRecord record, CancellationToken cancellationToken = default)
        {
            if (record is null) throw new ArgumentNullException(nameof(record));
            var path = FilePath(record.OutboxId);
            await FileJsonDocumentStore.WriteAtomicAsync(path, ToDoc(record), s_json, cancellationToken).ConfigureAwait(false);
        }

        public Task<IReadOnlyList<OutboxRecord>> FetchPendingAsync(int batchSize, CancellationToken cancellationToken = default)
        {
            var pending = new List<OutboxRecord>(batchSize);
            foreach (var entry in EnumerateAll(cancellationToken, "fetch pending")
                .Where(entry => string.Equals(entry.Doc.Status, "Pending", StringComparison.OrdinalIgnoreCase))
                .OrderBy(entry => entry.Doc.CreatedAt))
            {
                var record = TryToRecord(entry.Doc, entry.Path, "fetch pending");
                if (record is null)
                    continue;

                pending.Add(record);
                if (pending.Count >= batchSize)
                    break;
            }

            return Task.FromResult<IReadOnlyList<OutboxRecord>>(pending);
        }

        public async Task MarkDispatchedAsync(string outboxId, CancellationToken cancellationToken = default)
        {
            var path = FilePath(outboxId);
            var doc = await ReadDocAsync(path, cancellationToken, "mark dispatched").ConfigureAwait(false);
            if (doc is null) return;
            doc.Status = "Dispatched";
            doc.DispatchedAt = DateTime.UtcNow;
            await FileJsonDocumentStore.WriteAtomicAsync(path, doc, s_json, cancellationToken).ConfigureAwait(false);
        }

        public async Task MarkFailedAsync(string outboxId, string reason, CancellationToken cancellationToken = default)
        {
            var path = FilePath(outboxId);
            var doc = await ReadDocAsync(path, cancellationToken, "mark failed").ConfigureAwait(false);
            if (doc is null) return;
            doc.Status = "Failed";
            doc.FailedAt = DateTime.UtcNow;
            doc.FailureReason = reason;
            doc.AttemptCount++;
            await FileJsonDocumentStore.WriteAtomicAsync(path, doc, s_json, cancellationToken).ConfigureAwait(false);
        }

        public Task AbandonStaleAsync(TimeSpan maxAge, CancellationToken cancellationToken = default)
        {
            var cutoff = DateTime.UtcNow - maxAge;
            foreach (var entry in EnumerateAll(cancellationToken, "abandon stale"))
            {
                var doc = entry.Doc;
                if (doc.Status == "Pending" && doc.CreatedAt < cutoff)
                {
                    doc.Status = "Abandoned";
                    FileJsonDocumentStore.WriteAtomic(entry.Path, doc, s_json, cancellationToken);
                }
            }
            return Task.CompletedTask;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string FilePath(string outboxId) =>
            Path.Combine(_dir, $"{CrossPlatformPath.SanitizeName(outboxId)}.json");

        private IEnumerable<(OutboxDoc Doc, string Path)> EnumerateAll(CancellationToken ct, string operation)
        {
            foreach (var file in Directory.EnumerateFiles(_dir, "*.json"))
            {
                ct.ThrowIfCancellationRequested();
                OutboxDoc doc = null;
                try { doc = FileJsonDocumentStore.Read<OutboxDoc>(file, s_json, ct); }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "Outbox store {Operation} skipped corrupt outbox document at {OutboxPath}",
                        operation,
                        file);
                }

                if (doc is not null)
                    yield return (doc, file);
            }
        }

        private async Task<OutboxDoc> ReadDocAsync(string path, CancellationToken ct, string operation)
        {
            if (!File.Exists(path)) return null;
            try
            {
                return await FileJsonDocumentStore.ReadAsync<OutboxDoc>(path, s_json, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Outbox store {Operation} skipped corrupt outbox document at {OutboxPath}",
                    operation,
                    path);
                return null;
            }
        }

        private OutboxRecord TryToRecord(OutboxDoc doc, string path, string operation)
        {
            try
            {
                return FromDoc(doc);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Outbox store {Operation} skipped corrupt outbox record at {OutboxPath}",
                    operation,
                    path);
                return null;
            }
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
