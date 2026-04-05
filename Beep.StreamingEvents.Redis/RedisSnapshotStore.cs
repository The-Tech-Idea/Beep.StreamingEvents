using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="ISnapshotStore{TState}"/>.</summary>
    public sealed class RedisSnapshotStore<TState> : ISnapshotStore<TState>
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();

        public RedisSnapshotStore(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisSnapshotStore(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task SaveSnapshotAsync(SnapshotRecord<TState> snapshot, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(snapshot);
            var snapKey = $"beep:snap:{snapshot.StreamId}:{snapshot.SnapshotId}";
            var indexKey = $"beep:snap:idx:{snapshot.StreamId}";
            var json = JsonSerializer.Serialize(snapshot);
            await Db.StringSetAsync(snapKey, json).ConfigureAwait(false);
            await Db.SortedSetAddAsync(indexKey, snapshot.SnapshotId, snapshot.AtVersion).ConfigureAwait(false);
        }

        public async Task<SnapshotRecord<TState>?> TryLoadLatestAsync(string streamId, CancellationToken ct = default)
        {
            var indexKey = $"beep:snap:idx:{streamId}";
            var latest = await Db.SortedSetRangeByRankAsync(indexKey, 0, 0, Order.Descending).ConfigureAwait(false);
            if (latest.Length == 0) return null;
            var json = (string?)(await Db.StringGetAsync($"beep:snap:{streamId}:{latest[0]}").ConfigureAwait(false));
            return json is null ? null : JsonSerializer.Deserialize<SnapshotRecord<TState>>(json);
        }

        public async Task DeleteSnapshotsOlderThanAsync(string streamId, long olderThanVersion, CancellationToken ct = default)
        {
            var indexKey = $"beep:snap:idx:{streamId}";
            var old = await Db.SortedSetRangeByScoreAsync(indexKey, double.NegativeInfinity, olderThanVersion - 1).ConfigureAwait(false);
            foreach (var id in old)
            {
                await Db.KeyDeleteAsync($"beep:snap:{streamId}:{id}").ConfigureAwait(false);
                await Db.SortedSetRemoveAsync(indexKey, id).ConfigureAwait(false);
            }
        }

        public async Task<IReadOnlyList<SnapshotRecord<TState>>> ListSnapshotsAsync(string streamId, CancellationToken ct = default)
        {
            var indexKey = $"beep:snap:idx:{streamId}";
            var ids = await Db.SortedSetRangeByRankAsync(indexKey, 0, -1, Order.Descending).ConfigureAwait(false);
            var results = new List<SnapshotRecord<TState>>();
            foreach (var id in ids)
            {
                var json = (string?)(await Db.StringGetAsync($"beep:snap:{streamId}:{id}").ConfigureAwait(false));
                if (json is not null) results.Add(JsonSerializer.Deserialize<SnapshotRecord<TState>>(json)!);
            }
            return results;
        }
    }
}
