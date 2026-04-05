using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="IOffsetSeeker"/>.</summary>
    public sealed class RedisOffsetSeeker : IOffsetSeeker
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();

        public RedisOffsetSeeker(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisOffsetSeeker(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task SeekAsync(SeekRequest request, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            foreach (var partition in request.Partitions)
            {
                long targetOffset;
                if (request.Target == OffsetResetTarget.Latest)
                {
                    var hwmKey = $"beep:lag:hwm:{request.Topic}:{partition}";
                    var val = (string?)(await Db.StringGetAsync(hwmKey).ConfigureAwait(false));
                    targetOffset = long.TryParse(val, out var n) ? n : 0L;
                }
                else
                {
                    targetOffset = request.Target == OffsetResetTarget.SpecificOffset
                        ? request.SpecificOffset ?? 0L : 0L;
                }
                await Db.StringSetAsync(OffsetKey(request.Topic, partition, request.ConsumerGroup), targetOffset.ToString()).ConfigureAwait(false);
            }
        }

        public async Task<IReadOnlyList<SeekResult>> SeekToTimestampAsync(SeekToTimestampRequest request, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            // Redis has no native timestamp-per-partition lookup; default to beginning offset = 0
            var results = new List<SeekResult>();
            foreach (var partition in request.Partitions)
            {
                var key = OffsetKey(request.Topic, partition, request.ConsumerGroup);
                await Db.StringSetAsync(key, "0").ConfigureAwait(false);
                results.Add(new SeekResult(request.Topic, partition, 0, 0, true));
            }
            return results;
        }

        public async Task SeekToBeginningAsync(string topic, IReadOnlyList<int> partitions, CancellationToken ct = default)
        {
            foreach (var p in partitions)
                await Db.StringSetAsync(OffsetKey(topic, p, "*"), "0").ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<SeekResult>> SeekToEndAsync(string topic, IReadOnlyList<int> partitions, CancellationToken ct = default)
        {
            var results = new List<SeekResult>();
            foreach (var p in partitions)
            {
                var hwmKey = $"beep:lag:hwm:{topic}:{p}";
                var val = (string?)(await Db.StringGetAsync(hwmKey).ConfigureAwait(false));
                long offset = long.TryParse(val, out var n) ? n : 0;
                await Db.StringSetAsync(OffsetKey(topic, p, "*"), offset.ToString()).ConfigureAwait(false);
                results.Add(new SeekResult(topic, p, offset, 0, true));
            }
            return results;
        }

        private static string OffsetKey(string topic, int partition, string consumerGroup)
            => $"beep:offset:{topic}:{partition}:{consumerGroup}";
    }
}
