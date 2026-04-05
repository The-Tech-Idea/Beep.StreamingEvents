using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="ICheckpointStore"/> for durable consumer checkpoint persistence.
    /// Uses a <c>_checkpoints</c> collection with composite key documents.
    /// </summary>
    public sealed class LiteDBCheckpointStore : ICheckpointStore
    {
        private const string CollectionName = "_checkpoints";
        private readonly string _connectionString;
        private LiteDatabase _db;

        public LiteDBCheckpointStore(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                                ?? "Filename=beep_stream.db;Connection=shared";
            Initialize();
        }

        public LiteDBCheckpointStore(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            Initialize();
        }

        private void Initialize()
        {
            _db = new LiteDatabase(_connectionString);
            var col = _db.GetCollection<CheckpointDoc>(CollectionName);
            col.EnsureIndex(x => x.ConsumerGroup);
        }

        public Task CommitAsync(CheckpointRecord checkpoint, CancellationToken cancellationToken = default)
        {
            if (checkpoint is null) throw new ArgumentNullException(nameof(checkpoint));

            var col = _db.GetCollection<CheckpointDoc>(CollectionName);
            var id = BuildKey(checkpoint.Topic, checkpoint.PartitionKey, checkpoint.ConsumerGroup);

            var doc = new CheckpointDoc
            {
                Id = id,
                Topic = checkpoint.Topic,
                PartitionKey = checkpoint.PartitionKey,
                ConsumerGroup = checkpoint.ConsumerGroup,
                OffsetToken = checkpoint.OffsetToken,
                SequenceNumber = checkpoint.SequenceNumber,
                EventId = checkpoint.EventId,
                CommittedAt = checkpoint.CommittedAt.UtcDateTime
            };

            col.Upsert(doc);
            return Task.CompletedTask;
        }

        public Task<CheckpointRecord?> GetAsync(string topic, string partitionKey, string consumerGroup, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<CheckpointDoc>(CollectionName);
            var id = BuildKey(topic, partitionKey, consumerGroup);
            var doc = col.FindById(id);

            if (doc is null)
                return Task.FromResult<CheckpointRecord?>(null);

            return Task.FromResult<CheckpointRecord?>(new CheckpointRecord
            {
                Topic = doc.Topic,
                PartitionKey = doc.PartitionKey,
                ConsumerGroup = doc.ConsumerGroup,
                OffsetToken = doc.OffsetToken,
                SequenceNumber = doc.SequenceNumber,
                EventId = doc.EventId,
                CommittedAt = new DateTimeOffset(doc.CommittedAt, TimeSpan.Zero)
            });
        }

        public Task PruneAsync(DateTime olderThan, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<CheckpointDoc>(CollectionName);
            col.DeleteMany(x => x.CommittedAt < olderThan);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<CheckpointRecord>> ListAsync(string consumerGroup, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<CheckpointDoc>(CollectionName);
            var docs = col.Find(x => x.ConsumerGroup == consumerGroup).ToList();

            IReadOnlyList<CheckpointRecord> result = docs.Select(d => new CheckpointRecord
            {
                Topic = d.Topic,
                PartitionKey = d.PartitionKey,
                ConsumerGroup = d.ConsumerGroup,
                OffsetToken = d.OffsetToken,
                SequenceNumber = d.SequenceNumber,
                EventId = d.EventId,
                CommittedAt = new DateTimeOffset(d.CommittedAt, TimeSpan.Zero)
            }).ToList();

            return Task.FromResult(result);
        }

        private static string BuildKey(string topic, string partition, string group) =>
            $"{topic}::{partition}::{group}";

        private class CheckpointDoc
        {
            [BsonId]
            public string Id { get; set; }
            public string Topic { get; set; }
            public string PartitionKey { get; set; }
            public string ConsumerGroup { get; set; }
            public string OffsetToken { get; set; }
            public long SequenceNumber { get; set; }
            public string EventId { get; set; }
            public DateTime CommittedAt { get; set; }
        }
    }
}
