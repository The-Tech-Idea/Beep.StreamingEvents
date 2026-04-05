using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IOffsetSeeker"/> for consumer offset management.
    /// Persists per-topic/partition offsets and partition bounds to LiteDB collections.
    /// </summary>
    public sealed class LiteDBOffsetSeeker : IOffsetSeeker
    {
        private readonly ILiteCollection<OffsetDoc> _offsets;
        private readonly ILiteCollection<BoundsDoc> _bounds;

        public LiteDBOffsetSeeker(BeepStreamConfigFile config)
        {
            var connStr = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                          ?? "Filename=beep_stream.db;Connection=shared";
            var db = new LiteDatabase(connStr);
            _offsets = db.GetCollection<OffsetDoc>("_offset_seeker");
            _bounds = db.GetCollection<BoundsDoc>("_offset_seeker_bounds");
        }

        public LiteDBOffsetSeeker(LiteDatabase db)
        {
            ArgumentNullException.ThrowIfNull(db);
            _offsets = db.GetCollection<OffsetDoc>("_offset_seeker");
            _bounds = db.GetCollection<BoundsDoc>("_offset_seeker_bounds");
        }

        // ── IOffsetSeeker ─────────────────────────────────────────────────────

        public Task SeekAsync(SeekRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            foreach (var partition in request.Partitions)
            {
                long targetOffset = request.Target switch
                {
                    OffsetResetTarget.Earliest => GetMinOffset(request.Topic, partition),
                    OffsetResetTarget.Latest => GetMaxOffset(request.Topic, partition),
                    OffsetResetTarget.SpecificOffset => request.SpecificOffset ?? 0,
                    OffsetResetTarget.Timestamp => 0,
                    _ => 0
                };

                UpsertOffset(request.Topic, request.ConsumerGroup, partition, targetOffset);
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<SeekResult>> SeekToTimestampAsync(
            SeekToTimestampRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var results = new List<SeekResult>();
            foreach (var partition in request.Partitions)
            {
                var previous = GetOffset(request.Topic, request.ConsumerGroup, partition);
                var target = GetMinOffset(request.Topic, partition);
                UpsertOffset(request.Topic, request.ConsumerGroup, partition, target);

                results.Add(new SeekResult(request.Topic, partition, target, previous, true));
            }

            return Task.FromResult<IReadOnlyList<SeekResult>>(results);
        }

        public Task SeekToBeginningAsync(
            string topic, IReadOnlyList<int> partitions, CancellationToken cancellationToken = default)
        {
            foreach (var partition in partitions)
            {
                var min = GetMinOffset(topic, partition);
                UpsertOffset(topic, string.Empty, partition, min);
            }
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<SeekResult>> SeekToEndAsync(
            string topic, IReadOnlyList<int> partitions, CancellationToken cancellationToken = default)
        {
            var results = new List<SeekResult>();
            foreach (var partition in partitions)
            {
                var previous = GetOffset(topic, string.Empty, partition);
                var max = GetMaxOffset(topic, partition);
                UpsertOffset(topic, string.Empty, partition, max);

                results.Add(new SeekResult(topic, partition, max, previous, true));
            }

            return Task.FromResult<IReadOnlyList<SeekResult>>(results);
        }

        // ── Setup helper ──────────────────────────────────────────────────────

        /// <summary>Registers known partition bounds for SeekToBeginning/SeekToEnd.</summary>
        public void SetPartitionBounds(string topic, int partition, long minOffset, long maxOffset)
        {
            var key = BoundsKey(topic, partition);
            _bounds.Upsert(new BoundsDoc
            {
                Id = key,
                Topic = topic,
                PartitionId = partition,
                MinOffset = minOffset,
                MaxOffset = maxOffset
            });
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private void UpsertOffset(string topic, string consumerGroup, int partition, long offset)
        {
            var key = OffsetKey(topic, consumerGroup, partition);
            _offsets.Upsert(new OffsetDoc
            {
                Id = key,
                Topic = topic,
                ConsumerGroup = consumerGroup ?? string.Empty,
                PartitionId = partition,
                CurrentOffset = offset
            });
        }

        private long GetOffset(string topic, string consumerGroup, int partition)
        {
            var doc = _offsets.FindById(OffsetKey(topic, consumerGroup, partition));
            return doc?.CurrentOffset ?? 0;
        }

        private long GetMinOffset(string topic, int partition)
        {
            var doc = _bounds.FindById(BoundsKey(topic, partition));
            return doc?.MinOffset ?? 0;
        }

        private long GetMaxOffset(string topic, int partition)
        {
            var doc = _bounds.FindById(BoundsKey(topic, partition));
            return doc?.MaxOffset ?? 0;
        }

        private static string OffsetKey(string topic, string consumerGroup, int partition)
            => $"{topic}::{consumerGroup}::{partition}";

        private static string BoundsKey(string topic, int partition)
            => $"{topic}::{partition}";

        // ── Inner documents ───────────────────────────────────────────────────

        private sealed class OffsetDoc
        {
            [BsonId]
            public string Id { get; set; } = string.Empty;
            public string Topic { get; set; } = string.Empty;
            public string ConsumerGroup { get; set; } = string.Empty;
            public int PartitionId { get; set; }
            public long CurrentOffset { get; set; }
        }

        private sealed class BoundsDoc
        {
            [BsonId]
            public string Id { get; set; } = string.Empty;
            public string Topic { get; set; } = string.Empty;
            public int PartitionId { get; set; }
            public long MinOffset { get; set; }
            public long MaxOffset { get; set; }
        }
    }
}
