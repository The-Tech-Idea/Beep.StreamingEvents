using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IConsumerLagMonitor"/>.
    /// Computes lag from committed offsets stored in <c>_stream_checkpoints</c> and
    /// a high-water mark collection populated via <see cref="RecordPublished"/>.
    /// </summary>
    public sealed class LiteDBConsumerLagMonitor : IConsumerLagMonitor
    {
        private sealed class HwmDoc
        {
            [BsonId]
            public string Id { get; set; } // "topic|partition"
            public string Topic { get; set; }
            public int Partition { get; set; }
            public long HighWatermark { get; set; }
        }

        private sealed class CheckpointDoc
        {
            [BsonId]
            public string Id { get; set; } // "topic|partition|group"
            public string Topic { get; set; }
            public int Partition { get; set; }
            public string ConsumerGroup { get; set; }
            public long OffsetValue { get; set; }
        }

        private readonly string _connectionString;
        private readonly ConcurrentDictionary<(string Topic, string Group), byte> _registered = new();
        private readonly ConcurrentDictionary<(string Topic, string Group), long> _prevLag = new();

        public LiteDBConsumerLagMonitor(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.litedb")
                                ?? "Filename=beep_stream.litedb";
        }

        public LiteDBConsumerLagMonitor(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── IConsumerLagMonitor ───────────────────────────────────────────────

        public void RegisterGroup(string topic, string consumerGroup)
            => _registered.TryAdd((topic, consumerGroup), 0);

        public void UnregisterGroup(string topic, string consumerGroup)
        {
            _registered.TryRemove((topic, consumerGroup), out _);
            _prevLag.TryRemove((topic, consumerGroup), out _);
        }

        public Task<ConsumerGroupLagReport> GetLagAsync(
            string topic, string consumerGroup,
            CancellationToken cancellationToken = default)
        {
            var snapshot = BuildSnapshot(topic, consumerGroup);
            return Task.FromResult(new ConsumerGroupLagReport
            {
                ConsumerGroup = consumerGroup,
                SampledAt = DateTimeOffset.UtcNow,
                Snapshots = new[] { snapshot }
            });
        }

        public Task<IReadOnlyList<ConsumerGroupLagReport>> GetAllLagsAsync(
            CancellationToken cancellationToken = default)
        {
            var byGroup = new Dictionary<string, List<LagSnapshot>>(StringComparer.Ordinal);
            foreach (var key in _registered.Keys)
            {
                var snap = BuildSnapshot(key.Topic, key.Group);
                if (!byGroup.TryGetValue(key.Group, out var list))
                {
                    list = new List<LagSnapshot>();
                    byGroup[key.Group] = list;
                }
                list.Add(snap);
            }

            var reports = new List<ConsumerGroupLagReport>(byGroup.Count);
            foreach (var kv in byGroup)
            {
                reports.Add(new ConsumerGroupLagReport
                {
                    ConsumerGroup = kv.Key,
                    SampledAt = DateTimeOffset.UtcNow,
                    Snapshots = kv.Value.AsReadOnly()
                });
            }
            return Task.FromResult<IReadOnlyList<ConsumerGroupLagReport>>(reports);
        }

        public async IAsyncEnumerable<ConsumerGroupLagReport> PollAsync(
            TimeSpan interval,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var reports = await GetAllLagsAsync(cancellationToken).ConfigureAwait(false);
                foreach (var r in reports)
                    yield return r;
                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            }
        }

        // ── Public helpers ────────────────────────────────────────────────────

        /// <summary>Records a published message for HWM tracking.</summary>
        public void RecordPublished(string topic, int partition = 0)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<HwmDoc>("_lag_high_watermark");
            var id = $"{topic}|{partition}";
            var existing = col.FindById(id);
            if (existing != null)
            {
                existing.HighWatermark++;
                col.Update(existing);
            }
            else
            {
                col.Insert(new HwmDoc { Id = id, Topic = topic, Partition = partition, HighWatermark = 1 });
            }
        }

        // ── Internal ──────────────────────────────────────────────────────────

        private LagSnapshot BuildSnapshot(string topic, string consumerGroup)
        {
            using var db = new LiteDatabase(_connectionString);

            // HWM
            var hwmCol = db.GetCollection<HwmDoc>("_lag_high_watermark");
            var hwmDocs = hwmCol.Find(d => d.Topic == topic).ToList();
            long hwm = hwmDocs.Sum(d => d.HighWatermark);

            // Committed offset
            var cpCol = db.GetCollection<CheckpointDoc>("_stream_checkpoints");
            var cpDocs = cpCol.Find(d => d.Topic == topic && d.ConsumerGroup == consumerGroup).ToList();
            long committed = cpDocs.Sum(d => d.OffsetValue);

            var lag = Math.Max(0L, hwm - committed);
            var trend = LagTrend.Unknown;
            long? prevLag = null;

            if (_prevLag.TryGetValue((topic, consumerGroup), out var prev))
            {
                prevLag = prev;
                trend = lag > prev ? LagTrend.Growing
                      : lag < prev ? LagTrend.Shrinking
                      : LagTrend.Stable;
            }
            _prevLag[(topic, consumerGroup)] = lag;

            return new LagSnapshot
            {
                Topic = topic,
                Partition = 0,
                ConsumerGroup = consumerGroup,
                CommittedOffset = committed,
                HighWatermark = hwm,
                Trend = trend,
                PreviousLag = prevLag,
                SampledAt = DateTimeOffset.UtcNow
            };
        }
    }
}
