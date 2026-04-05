using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="IOffsetSeeker"/>.</summary>
    public sealed class SqlServerOffsetSeeker : IOffsetSeeker
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerOffsetSeeker(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerOffsetSeeker(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task SeekAsync(SeekRequest request, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow.ToString("o");
            await using var conn = OpenConnection();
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
                cmd.CommandText = @"MERGE offset_store AS t
                    USING(VALUES(@topic,@part,@cg,@offset,@now)) AS s(topic,partition,consumer_group,committed_offset,updated_at)
                    ON t.topic=s.topic AND t.partition=s.partition AND t.consumer_group=s.consumer_group
                    WHEN MATCHED THEN UPDATE SET committed_offset=s.committed_offset,updated_at=s.updated_at
                    WHEN NOT MATCHED THEN INSERT(topic,partition,consumer_group,committed_offset,updated_at) VALUES(s.topic,s.partition,s.consumer_group,s.committed_offset,s.updated_at);";
                cmd.Parameters.AddWithValue("@topic", request.Topic); cmd.Parameters.AddWithValue("@part", partition);
                cmd.Parameters.AddWithValue("@cg", request.ConsumerGroup); cmd.Parameters.AddWithValue("@offset", targetOffset);
                cmd.Parameters.AddWithValue("@now", now);
                await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }

        private async Task<long> GetBoundAsync(SqlConnection conn, string topic, int partition, string col, CancellationToken ct)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT ISNULL({col},0) FROM partition_bounds WHERE topic=@t AND partition=@p;";
            cmd.Parameters.AddWithValue("@t", topic); cmd.Parameters.AddWithValue("@p", partition);
            var r = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return r is long l ? l : 0;
        }

        public async Task<IReadOnlyList<SeekResult>> SeekToTimestampAsync(SeekToTimestampRequest request, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            var results = new List<SeekResult>();
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT partition,min_offset FROM partition_bounds WHERE topic=@topic;";
            cmd.Parameters.AddWithValue("@topic", request.Topic);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
                results.Add(new SeekResult(request.Topic, r.GetInt32(0), r.GetInt64(1), 0, true));
            return results;
        }

        public async Task SeekToBeginningAsync(string topic, IReadOnlyList<int> partitions, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow.ToString("o");
            await using var conn = OpenConnection();
            foreach (var p in partitions)
            {
                await using var pbCmd = conn.CreateCommand();
                pbCmd.CommandText = "SELECT min_offset FROM partition_bounds WHERE topic=@t AND partition=@p;";
                pbCmd.Parameters.AddWithValue("@t", topic); pbCmd.Parameters.AddWithValue("@p", p);
                var minOffset = await pbCmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
                long offset = minOffset is long l ? l : 0L;
                await using var uCmd = conn.CreateCommand();
                uCmd.CommandText = @"MERGE offset_store AS t
                    USING(VALUES(@t,@p,'_beginning',@off,@now)) AS s(topic,partition,consumer_group,committed_offset,updated_at)
                    ON t.topic=s.topic AND t.partition=s.partition AND t.consumer_group=s.consumer_group
                    WHEN MATCHED THEN UPDATE SET committed_offset=s.committed_offset,updated_at=s.updated_at
                    WHEN NOT MATCHED THEN INSERT(topic,partition,consumer_group,committed_offset,updated_at) VALUES(s.topic,s.partition,s.consumer_group,s.committed_offset,s.updated_at);";
                uCmd.Parameters.AddWithValue("@t", topic); uCmd.Parameters.AddWithValue("@p", p);
                uCmd.Parameters.AddWithValue("@off", offset); uCmd.Parameters.AddWithValue("@now", now);
                await uCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }

        public async Task<IReadOnlyList<SeekResult>> SeekToEndAsync(string topic, IReadOnlyList<int> partitions, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            var results = new List<SeekResult>();
            await using var conn = OpenConnection();
            foreach (var p in partitions)
            {
                long maxOffset = await GetBoundAsync(conn, topic, p, "max_offset", ct).ConfigureAwait(false);
                results.Add(new SeekResult(topic, p, maxOffset, 0, true));
            }
            return results;
        }

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTablesAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'offset_store',N'U') IS NULL
                CREATE TABLE offset_store (
                    topic NVARCHAR(500) NOT NULL, partition INT NOT NULL, consumer_group NVARCHAR(500) NOT NULL,
                    committed_offset BIGINT NOT NULL, updated_at NVARCHAR(50) NOT NULL,
                    CONSTRAINT PK_offset_store PRIMARY KEY(topic,partition,consumer_group));
                IF OBJECT_ID(N'partition_bounds',N'U') IS NULL
                CREATE TABLE partition_bounds (
                    topic NVARCHAR(500) NOT NULL, partition INT NOT NULL,
                    min_offset BIGINT NOT NULL, max_offset BIGINT NOT NULL, updated_at NVARCHAR(50) NOT NULL,
                    CONSTRAINT PK_partition_bounds PRIMARY KEY(topic,partition));";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
