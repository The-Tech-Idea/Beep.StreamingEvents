using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="IOffsetSeeker"/>.</summary>
    public sealed class NpgsqlOffsetSeeker : IOffsetSeeker
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlOffsetSeeker(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlOffsetSeeker(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task SeekAsync(SeekRequest request, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            foreach (var partition in request.Partitions)
            {
                long targetOffset = request.Target switch
                {
                    OffsetResetTarget.Earliest => await GetBoundAsync(conn, request.Topic, partition, "min_offset", ct).ConfigureAwait(false),
                    OffsetResetTarget.Latest   => await GetBoundAsync(conn, request.Topic, partition, "max_offset", ct).ConfigureAwait(false),
                    OffsetResetTarget.SpecificOffset => request.SpecificOffset ?? 0,
                    _ => 0
                };
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = @"INSERT INTO offset_store(topic,partition_key,consumer_group,committed_offset,committed_at)
                    VALUES(@topic,@pk,@cg,@offset,@at)
                    ON CONFLICT(topic,partition_key,consumer_group) DO UPDATE SET
                    committed_offset=EXCLUDED.committed_offset,committed_at=EXCLUDED.committed_at;";
                cmd.Parameters.AddWithValue("@topic", request.Topic); cmd.Parameters.AddWithValue("@pk", partition);
                cmd.Parameters.AddWithValue("@cg", request.ConsumerGroup); cmd.Parameters.AddWithValue("@offset", targetOffset);
                cmd.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("O"));
                await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }

        private async Task<long> GetBoundAsync(NpgsqlConnection conn, string topic, int partition, string col, CancellationToken ct)
        {
            await using var q = conn.CreateCommand();
            q.CommandText = $"SELECT {col} FROM partition_bounds WHERE topic=@t AND partition_key=@p;";
            q.Parameters.AddWithValue("@t", topic); q.Parameters.AddWithValue("@p", partition);
            var result = await q.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return result is long l ? l : 0;
        }

        public async Task<IReadOnlyList<SeekResult>> SeekToTimestampAsync(SeekToTimestampRequest request, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            var results = new List<SeekResult>();
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            foreach (var partition in request.Partitions)
            {
                await using var q = conn.CreateCommand();
                q.CommandText = "SELECT committed_offset FROM offset_store WHERE topic=@topic AND partition_key=@pk AND consumer_group=@cg;";
                q.Parameters.AddWithValue("@topic", request.Topic); q.Parameters.AddWithValue("@pk", partition);
                q.Parameters.AddWithValue("@cg", request.ConsumerGroup);
                var prev = await q.ExecuteScalarAsync(ct).ConfigureAwait(false);
                long prevOffset = prev is long l ? l : 0;
                long targetOffset = await GetBoundAsync(conn, request.Topic, partition, "min_offset", ct).ConfigureAwait(false);
                results.Add(new SeekResult(request.Topic, partition, targetOffset, prevOffset, true));
            }
            return results;
        }

        public async Task SeekToBeginningAsync(string topic, IReadOnlyList<int> partitions, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            foreach (var p in partitions)
            {
                long minOffset = await GetBoundAsync(conn, topic, p, "min_offset", ct).ConfigureAwait(false);
                await using var u = conn.CreateCommand();
                u.CommandText = @"INSERT INTO offset_store(topic,partition_key,consumer_group,committed_offset,committed_at)
                    VALUES(@t,@p,'__seek__',@o,@at)
                    ON CONFLICT(topic,partition_key,consumer_group) DO UPDATE SET committed_offset=EXCLUDED.committed_offset,committed_at=EXCLUDED.committed_at;";
                u.Parameters.AddWithValue("@t", topic); u.Parameters.AddWithValue("@p", p); u.Parameters.AddWithValue("@o", minOffset);
                u.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("O"));
                await u.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }

        public async Task<IReadOnlyList<SeekResult>> SeekToEndAsync(string topic, IReadOnlyList<int> partitions, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            var results = new List<SeekResult>();
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            foreach (var p in partitions)
            {
                long maxOffset = await GetBoundAsync(conn, topic, p, "max_offset", ct).ConfigureAwait(false);
                results.Add(new SeekResult(topic, p, maxOffset, 0, true));
            }
            return results;
        }

        private Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken ct)
        {
            var c = new NpgsqlConnection(_connectionString); return c.OpenAsync(ct).ContinueWith(_ => c, ct);
        }

        private async Task EnsureTablesAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS offset_store(
                topic TEXT NOT NULL, partition_key TEXT NOT NULL, consumer_group TEXT NOT NULL,
                committed_offset BIGINT NOT NULL, committed_at TEXT NOT NULL,
                PRIMARY KEY(topic,partition_key,consumer_group));
                CREATE TABLE IF NOT EXISTS partition_bounds(
                topic TEXT NOT NULL, partition_key TEXT NOT NULL,
                min_offset BIGINT NOT NULL DEFAULT 0, max_offset BIGINT NOT NULL DEFAULT 0,
                PRIMARY KEY(topic,partition_key));";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
