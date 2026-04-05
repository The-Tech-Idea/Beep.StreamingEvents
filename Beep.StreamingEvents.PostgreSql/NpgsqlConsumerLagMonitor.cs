using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="IConsumerLagMonitor"/>.</summary>
    public sealed class NpgsqlConsumerLagMonitor : IConsumerLagMonitor
    {
        private readonly string _connectionString;
        private volatile bool _initialized;
        private readonly ConcurrentDictionary<string, byte> _registrations = new(StringComparer.Ordinal);

        public NpgsqlConsumerLagMonitor(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlConsumerLagMonitor(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public void RegisterGroup(string topic, string consumerGroup)
            => _registrations.TryAdd($"{topic}|{consumerGroup}", 0);

        public void UnregisterGroup(string topic, string consumerGroup)
            => _registrations.TryRemove($"{topic}|{consumerGroup}", out _);

        public async Task<ConsumerGroupLagReport> GetLagAsync(string topic, string consumerGroup, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT h.partition_key, COALESCE(h.high_water_mark,0), COALESCE(c.sequence_number,0)
                FROM stream_consumer_lag_hwm h
                LEFT JOIN stream_checkpoints c ON h.topic=c.topic AND h.partition_key=c.partition_key AND c.consumer_group=@cg
                WHERE h.topic=@topic;";
            cmd.Parameters.AddWithValue("@topic", topic); cmd.Parameters.AddWithValue("@cg", consumerGroup);
            var snapshots = new List<LagSnapshot>();
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                int.TryParse(r.GetString(0), out var partition);
                long hwm = r.GetInt64(1); long committed = r.GetInt64(2);
                snapshots.Add(new LagSnapshot { Topic=topic, Partition=partition, ConsumerGroup=consumerGroup, CommittedOffset=committed, HighWatermark=hwm, Trend=LagTrend.Unknown, PreviousLag=null, SampledAt=DateTimeOffset.UtcNow });
            }
            return new ConsumerGroupLagReport { ConsumerGroup=consumerGroup, SampledAt=DateTimeOffset.UtcNow, Snapshots=snapshots };
        }

        public async Task<IReadOnlyList<ConsumerGroupLagReport>> GetAllLagsAsync(CancellationToken ct = default)
        {
            var results = new List<ConsumerGroupLagReport>();
            foreach (var key in _registrations.Keys)
            {
                var parts = key.Split('|', 2);
                results.Add(await GetLagAsync(parts[0], parts[1], ct).ConfigureAwait(false));
            }
            return results;
        }

        public async IAsyncEnumerable<ConsumerGroupLagReport> PollAsync(TimeSpan interval, [EnumeratorCancellation] CancellationToken ct = default)
        {
            while (!ct.IsCancellationRequested)
            {
                foreach (var report in await GetAllLagsAsync(ct).ConfigureAwait(false)) yield return report;
                await Task.Delay(interval, ct).ConfigureAwait(false);
            }
        }

        private Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken ct)
        {
            var c = new NpgsqlConnection(_connectionString); return c.OpenAsync(ct).ContinueWith(_ => c, ct);
        }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS stream_consumer_lag_hwm(
                topic TEXT NOT NULL, partition_key TEXT NOT NULL,
                high_water_mark BIGINT NOT NULL DEFAULT 0, updated_at TEXT NOT NULL,
                PRIMARY KEY(topic,partition_key));";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
