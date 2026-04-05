using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="IConsumerLagMonitor"/>.</summary>
    public sealed class SqlServerConsumerLagMonitor : IConsumerLagMonitor
    {
        private readonly string _connectionString;
        private volatile bool _initialized;
        private readonly ConcurrentDictionary<(string topic, string group), byte> _registrations = new();

        public SqlServerConsumerLagMonitor(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerConsumerLagMonitor(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public void RegisterGroup(string topic, string consumerGroup)
            => _registrations.TryAdd((topic, consumerGroup), 0);

        public void UnregisterGroup(string topic, string consumerGroup)
            => _registrations.TryRemove((topic, consumerGroup), out _);

        public async Task<ConsumerGroupLagReport> GetLagAsync(string topic, string consumerGroup, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            var snapshots = new List<LagSnapshot>();
            await using (var hwmCmd = conn.CreateCommand())
            {
                hwmCmd.CommandText = @"SELECT h.partition, h.high_watermark,
                    ISNULL(c.sequence_number,0) AS committed_offset
                    FROM stream_consumer_lag_hwm h
                    LEFT JOIN stream_checkpoints c ON c.topic=h.topic AND c.partition_key=CAST(h.partition AS NVARCHAR(20)) AND c.consumer_group=@cg
                    WHERE h.topic=@topic;";
                hwmCmd.Parameters.AddWithValue("@topic", topic); hwmCmd.Parameters.AddWithValue("@cg", consumerGroup);
                await using var r = await hwmCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while (await r.ReadAsync(ct).ConfigureAwait(false))
                {
                    long hwm = r.GetInt64(1); long committed = r.GetInt64(2);
                    snapshots.Add(new LagSnapshot { Topic=topic, Partition=r.GetInt32(0), ConsumerGroup=consumerGroup, CommittedOffset=committed, HighWatermark=hwm, Trend=LagTrend.Unknown, PreviousLag=null, SampledAt=DateTimeOffset.UtcNow });
                }
            }
            return new ConsumerGroupLagReport { ConsumerGroup=consumerGroup, SampledAt=DateTimeOffset.UtcNow, Snapshots=snapshots };
        }

        public async Task<IReadOnlyList<ConsumerGroupLagReport>> GetAllLagsAsync(CancellationToken ct = default)
        {
            var results = new List<ConsumerGroupLagReport>();
            foreach (var reg in _registrations.Keys)
                results.Add(await GetLagAsync(reg.topic, reg.group, ct).ConfigureAwait(false));
            return results;
        }

        public async IAsyncEnumerable<ConsumerGroupLagReport> PollAsync(TimeSpan interval, [EnumeratorCancellation] CancellationToken ct = default)
        {
            while (!ct.IsCancellationRequested)
            {
                var reports = await GetAllLagsAsync(ct).ConfigureAwait(false);
                foreach (var r in reports) yield return r;
                await Task.Delay(interval, ct).ConfigureAwait(false);
            }
        }

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTablesAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'stream_consumer_lag_hwm',N'U') IS NULL
                CREATE TABLE stream_consumer_lag_hwm (
                    topic NVARCHAR(500) NOT NULL, partition INT NOT NULL,
                    high_watermark BIGINT NOT NULL, updated_at NVARCHAR(50) NOT NULL,
                    CONSTRAINT PK_lag_hwm PRIMARY KEY(topic,partition));";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
