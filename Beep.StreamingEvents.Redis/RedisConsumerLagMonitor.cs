using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="IConsumerLagMonitor"/>.</summary>
    public sealed class RedisConsumerLagMonitor : IConsumerLagMonitor
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();
        private readonly ConcurrentDictionary<string, (string topic, string group)> _registrations = new(StringComparer.Ordinal);

        public RedisConsumerLagMonitor(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisConsumerLagMonitor(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public void RegisterGroup(string topic, string consumerGroup)
            => _registrations[$"{topic}|{consumerGroup}"] = (topic, consumerGroup);

        public void UnregisterGroup(string topic, string consumerGroup)
            => _registrations.TryRemove($"{topic}|{consumerGroup}", out _);

        public async Task<ConsumerGroupLagReport> GetLagAsync(string topic, string consumerGroup, CancellationToken ct = default)
        {
            var server = _mux.GetServer(_mux.GetEndPoints()[0]);
            var snapshots = new List<LagSnapshot>();
            foreach (var key in server.Keys(pattern: $"beep:lag:hwm:{topic}:*"))
            {
                var parts = ((string)key).Split(':');
                if (!int.TryParse(parts[^1], out var partition)) continue;
                var hwmStr = (string?)(await Db.StringGetAsync(key).ConfigureAwait(false));
                long hwm = long.TryParse(hwmStr, out var h) ? h : 0;
                var commitStr = (string?)(await Db.StringGetAsync($"beep:offset:{topic}:{partition}:{consumerGroup}").ConfigureAwait(false));
                long committed = long.TryParse(commitStr, out var c) ? c : 0;
                snapshots.Add(new LagSnapshot { Topic=topic, Partition=partition, ConsumerGroup=consumerGroup, CommittedOffset=committed, HighWatermark=hwm, Trend=LagTrend.Unknown, PreviousLag=null, SampledAt=DateTimeOffset.UtcNow });
            }
            return new ConsumerGroupLagReport { ConsumerGroup=consumerGroup, SampledAt=DateTimeOffset.UtcNow, Snapshots=snapshots };
        }

        public async Task<IReadOnlyList<ConsumerGroupLagReport>> GetAllLagsAsync(CancellationToken ct = default)
        {
            var reports = new List<ConsumerGroupLagReport>();
            foreach (var entry in _registrations.Values)
                reports.Add(await GetLagAsync(entry.topic, entry.group, ct).ConfigureAwait(false));
            return reports;
        }

        public async IAsyncEnumerable<ConsumerGroupLagReport> PollAsync(TimeSpan interval, [EnumeratorCancellation] CancellationToken ct = default)
        {
            while (!ct.IsCancellationRequested)
            {
                foreach (var report in await GetAllLagsAsync(ct).ConfigureAwait(false))
                    yield return report;
                await Task.Delay(interval, ct).ConfigureAwait(false);
            }
        }
    }
}
