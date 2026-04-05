using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IDeadLetterWriter"/> for dead-letter quarantine storage.
    /// Uses a <c>_dead_letters</c> collection with indexes on OriginalTopic and Status.
    /// </summary>
    public sealed class LiteDBDeadLetterWriter : IDeadLetterWriter
    {
        private const string CollectionName = "_dead_letters";
        private readonly string _connectionString;
        private LiteDatabase _db;

        public LiteDBDeadLetterWriter(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                                ?? "Filename=beep_stream.db;Connection=shared";
            Initialize();
        }

        public LiteDBDeadLetterWriter(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            Initialize();
        }

        private void Initialize()
        {
            _db = new LiteDatabase(_connectionString);
            var col = _db.GetCollection<DeadLetterDoc>(CollectionName);
            col.EnsureIndex(x => x.OriginalTopic);
            col.EnsureIndex(x => x.Status);
            col.EnsureIndex(x => x.DeadLetterTopic);
        }

        public Task WriteAsync(DeadLetterRecord record, CancellationToken cancellationToken = default)
        {
            if (record is null) throw new ArgumentNullException(nameof(record));
            var col = _db.GetCollection<DeadLetterDoc>(CollectionName);
            col.Insert(ToDoc(record));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<DeadLetterRecord>> QueryAsync(string topic, int maxRecords = 100, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<DeadLetterDoc>(CollectionName);

            IEnumerable<DeadLetterDoc> docs = string.IsNullOrEmpty(topic)
                ? col.FindAll()
                : col.Find(x => x.OriginalTopic == topic);

            IReadOnlyList<DeadLetterRecord> result = docs
                .Take(maxRecords)
                .Select(FromDoc)
                .ToList();

            return Task.FromResult(result);
        }

        public Task ReplayAsync(string deadLetterId, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<DeadLetterDoc>(CollectionName);
            var doc = col.FindById(deadLetterId);
            if (doc is not null)
            {
                doc.Status = "Replayed";
                col.Update(doc);
            }
            return Task.CompletedTask;
        }

        public Task DiscardAsync(string deadLetterId, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<DeadLetterDoc>(CollectionName);
            var doc = col.FindById(deadLetterId);
            if (doc is not null)
            {
                doc.Status = "Discarded";
                col.Update(doc);
            }
            return Task.CompletedTask;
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
            OriginalPayloadBytes = r.OriginalPayloadBytes,
            OriginalHeadersJson = r.OriginalHeaders is { Count: > 0 }
                ? System.Text.Json.JsonSerializer.Serialize(r.OriginalHeaders)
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
            OriginalPayloadBytes = d.OriginalPayloadBytes,
            OriginalHeaders = !string.IsNullOrEmpty(d.OriginalHeadersJson)
                ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(d.OriginalHeadersJson)
                : null,
            Status = d.Status
        };

        private class DeadLetterDoc
        {
            [BsonId]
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
            public byte[] OriginalPayloadBytes { get; set; }
            public string OriginalHeadersJson { get; set; }
            public string Status { get; set; }
        }
    }
}
