using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="ICheckpointStore"/>.</summary>
    public sealed class RedisCheckpointStore : ICheckpointStore
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();

        public RedisCheckpointStore(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisCheckpointStore(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task CommitAsync(CheckpointRecord checkpoint, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(checkpoint);
            var key = $"beep:ckpt:{checkpoint.Topic}:{checkpoint.PartitionKey}:{checkpoint.ConsumerGroup}";
            await Db.HashSetAsync(key, new HashEntry[]
            {
                new("topic", checkpoint.Topic), new("partitionKey", checkpoint.PartitionKey),
                new("consumerGroup", checkpoint.ConsumerGroup), new("offsetToken", checkpoint.OffsetToken),
                new("sequenceNumber", checkpoint.SequenceNumber.ToString()),
                new("eventId", checkpoint.EventId ?? string.Empty),
                new("committedAt", checkpoint.CommittedAt.ToString("O"))
            }).ConfigureAwait(false);
        }

        public async Task<CheckpointRecord?> GetAsync(string topic, string partitionKey, string consumerGroup, CancellationToken ct = default)
        {
            var key = $"beep:ckpt:{topic}:{partitionKey}:{consumerGroup}";
            var entries = await Db.HashGetAllAsync(key).ConfigureAwait(false);
            if (entries.Length == 0) return null;
            var d = entries.ToDictionary();
            return new CheckpointRecord
            {
                Topic=d["topic"]!, PartitionKey=d["partitionKey"]!, ConsumerGroup=d["consumerGroup"]!,
                OffsetToken=d["offsetToken"]!, SequenceNumber=long.Parse(d["sequenceNumber"]!),
                EventId=d.TryGetValue("eventId", out var eid) && !string.IsNullOrEmpty(eid) ? (string?)eid : null,
                CommittedAt=DateTimeOffset.Parse(d["committedAt"]!)
            };
        }

        public async Task PruneAsync(DateTime olderThan, CancellationToken ct = default)
        {
            var server = _mux.GetServer(_mux.GetEndPoints()[0]);
            var keys = server.Keys(pattern: "beep:ckpt:*");
            foreach (var key in keys)
            {
                var d = (await Db.HashGetAllAsync(key).ConfigureAwait(false)).ToDictionary();
                if (d.TryGetValue("committedAt", out var ts) && DateTimeOffset.Parse(ts!).UtcDateTime < olderThan)
                    await Db.KeyDeleteAsync(key).ConfigureAwait(false);
            }
        }

        public async Task<IReadOnlyList<CheckpointRecord>> ListAsync(string consumerGroup, CancellationToken ct = default)
        {
            var server = _mux.GetServer(_mux.GetEndPoints()[0]);
            var results = new List<CheckpointRecord>();
            foreach (var key in server.Keys(pattern: $"beep:ckpt:*:*:{consumerGroup}"))
            {
                var d = (await Db.HashGetAllAsync(key).ConfigureAwait(false)).ToDictionary();
                if (d.Count == 0) continue;
                results.Add(new CheckpointRecord
                {
                    Topic=d["topic"]!, PartitionKey=d["partitionKey"]!, ConsumerGroup=d["consumerGroup"]!,
                    OffsetToken=d["offsetToken"]!, SequenceNumber=long.Parse(d["sequenceNumber"]!),
                    EventId=d.TryGetValue("eventId", out var eid) && !string.IsNullOrEmpty(eid) ? (string?)eid : null,
                    CommittedAt=DateTimeOffset.Parse(d["committedAt"]!)
                });
            }
            return results;
        }
    }
}
