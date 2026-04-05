using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IOutboxStore"/> for the transactional outbox pattern.
    /// Uses an <c>_outbox</c> collection with index on (Status, CreatedAt).
    /// </summary>
    public sealed class LiteDBOutboxStore : IOutboxStore
    {
        private const string CollectionName = "_outbox";
        private readonly string _connectionString;
        private LiteDatabase _db;

        public LiteDBOutboxStore(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                                ?? "Filename=beep_stream.db;Connection=shared";
            Initialize();
        }

        public LiteDBOutboxStore(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            Initialize();
        }

        private void Initialize()
        {
            _db = new LiteDatabase(_connectionString);
            var col = _db.GetCollection<OutboxDoc>(CollectionName);
            col.EnsureIndex(x => x.Status);
            col.EnsureIndex(x => x.CreatedAt);
        }

        public Task InsertAsync(OutboxRecord record, CancellationToken cancellationToken = default)
        {
            if (record is null) throw new ArgumentNullException(nameof(record));

            var col = _db.GetCollection<OutboxDoc>(CollectionName);
            col.Insert(ToDoc(record));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OutboxRecord>> FetchPendingAsync(int batchSize, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<OutboxDoc>(CollectionName);
            var docs = col.Find(x => x.Status == "Pending")
                         .OrderBy(x => x.CreatedAt)
                         .Take(batchSize)
                         .ToList();

            IReadOnlyList<OutboxRecord> result = docs.Select(FromDoc).ToList();
            return Task.FromResult(result);
        }

        public Task MarkDispatchedAsync(string outboxId, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<OutboxDoc>(CollectionName);
            var doc = col.FindById(outboxId);
            if (doc is not null)
            {
                doc.Status = "Dispatched";
                doc.DispatchedAt = DateTime.UtcNow;
                col.Update(doc);
            }
            return Task.CompletedTask;
        }

        public Task MarkFailedAsync(string outboxId, string reason, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<OutboxDoc>(CollectionName);
            var doc = col.FindById(outboxId);
            if (doc is not null)
            {
                doc.Status = "Failed";
                doc.FailedAt = DateTime.UtcNow;
                doc.FailureReason = reason;
                doc.AttemptCount++;
                col.Update(doc);
            }
            return Task.CompletedTask;
        }

        public Task AbandonStaleAsync(TimeSpan maxAge, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<OutboxDoc>(CollectionName);
            var cutoff = DateTime.UtcNow - maxAge;
            var stale = col.Find(x => x.Status == "Pending" && x.CreatedAt < cutoff).ToList();

            foreach (var doc in stale)
            {
                doc.Status = "Abandoned";
                col.Update(doc);
            }
            return Task.CompletedTask;
        }

        private static OutboxDoc ToDoc(OutboxRecord r) => new()
        {
            OutboxId = r.OutboxId,
            IdempotencyKey = r.IdempotencyKey,
            Topic = r.Topic,
            EventType = r.EventType,
            EventId = r.EventId,
            PayloadBytes = r.PayloadBytes,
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
            PayloadBytes = d.PayloadBytes,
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

        private class OutboxDoc
        {
            [BsonId]
            public string OutboxId { get; set; }
            public string IdempotencyKey { get; set; }
            public string Topic { get; set; }
            public string EventType { get; set; }
            public string EventId { get; set; }
            public byte[] PayloadBytes { get; set; }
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
