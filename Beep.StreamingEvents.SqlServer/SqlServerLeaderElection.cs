using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="ILeaderElection"/>.</summary>
    public sealed class SqlServerLeaderElection : ILeaderElection
    {
        private readonly string _connectionString;
        private volatile bool _initialized;
        private readonly ConcurrentDictionary<string, string> _leaderTokens = new(StringComparer.Ordinal);

        public SqlServerLeaderElection(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerLeaderElection(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<bool> TryBecomeLeaderAsync(string resourceName, string instanceId, TimeSpan ttl, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            var expiresAt = now.Add(ttl);
            var token = Guid.NewGuid().ToString("N");

            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction(System.Data.IsolationLevel.Serializable);

            bool hasActiveLease = false;
            await using (var sel = conn.CreateCommand())
            {
                sel.Transaction = tx;
                sel.CommandText = "SELECT expires_at FROM leader_election WITH(UPDLOCK) WHERE resource_name=@r;";
                sel.Parameters.AddWithValue("@r", resourceName);
                await using var r = await sel.ExecuteReaderAsync(ct).ConfigureAwait(false);
                if (await r.ReadAsync(ct).ConfigureAwait(false))
                    hasActiveLease = now < DateTimeOffset.Parse(r.GetString(0));
            }
            if (hasActiveLease) { tx.Rollback(); return false; }

            await using (var upsert = conn.CreateCommand())
            {
                upsert.Transaction = tx;
                upsert.CommandText = @"MERGE leader_election AS t
                    USING (VALUES(@r,@i,@tok,@a,@e)) AS s(resource_name,instance_id,lock_token,acquired_at,expires_at)
                    ON t.resource_name=s.resource_name
                    WHEN MATCHED THEN UPDATE SET instance_id=s.instance_id,lock_token=s.lock_token,acquired_at=s.acquired_at,expires_at=s.expires_at
                    WHEN NOT MATCHED THEN INSERT(resource_name,instance_id,lock_token,acquired_at,expires_at) VALUES(s.resource_name,s.instance_id,s.lock_token,s.acquired_at,s.expires_at);";
                upsert.Parameters.AddWithValue("@r", resourceName); upsert.Parameters.AddWithValue("@i", instanceId);
                upsert.Parameters.AddWithValue("@tok", token); upsert.Parameters.AddWithValue("@a", now.ToString("O"));
                upsert.Parameters.AddWithValue("@e", expiresAt.ToString("O"));
                await upsert.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            tx.Commit();
            _leaderTokens[$"{resourceName}|{instanceId}"] = token;
            return true;
        }

        public async Task ResignAsync(string resourceName, string instanceId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var key = $"{resourceName}|{instanceId}";
            if (!_leaderTokens.TryGetValue(key, out var token)) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM leader_election WHERE resource_name=@r AND lock_token=@t;";
            cmd.Parameters.AddWithValue("@r", resourceName); cmd.Parameters.AddWithValue("@t", token);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _leaderTokens.TryRemove(key, out _);
        }

        public async Task<string?> GetCurrentLeaderAsync(string resourceName, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT instance_id FROM leader_election WHERE resource_name=@r AND expires_at>@now;";
            cmd.Parameters.AddWithValue("@r", resourceName); cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) as string;
        }

        public async Task<bool> IsLeaderAsync(string resourceName, string instanceId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM leader_election WHERE resource_name=@r AND instance_id=@i AND expires_at>@now;";
            cmd.Parameters.AddWithValue("@r", resourceName); cmd.Parameters.AddWithValue("@i", instanceId);
            cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
        }

        public async IAsyncEnumerable<LeadershipChangedEventArgs> WatchLeadershipAsync(string resourceName, [EnumeratorCancellation] CancellationToken ct = default)
        {
            string? lastLeader = null;
            while (!ct.IsCancellationRequested)
            {
                var current = await GetCurrentLeaderAsync(resourceName, ct).ConfigureAwait(false);
                if (current != lastLeader)
                {
                    var prev = lastLeader == null ? LeadershipState.Unknown
                             : string.IsNullOrEmpty(lastLeader) ? LeadershipState.Following
                             : LeadershipState.Leading;
                    var next = string.IsNullOrEmpty(current) ? LeadershipState.Following : LeadershipState.Leading;
                    yield return new LeadershipChangedEventArgs { PreviousState=prev, NewState=next, LeaderId=current, ResourceName=resourceName };
                    lastLeader = current;
                }
                await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
            }
        }

        public async Task<bool> RenewLeadershipAsync(string resourceName, string instanceId, TimeSpan ttl, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var key = $"{resourceName}|{instanceId}";
            if (!_leaderTokens.TryGetValue(key, out var token)) return false;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE leader_election SET expires_at=@e WHERE resource_name=@r AND lock_token=@t;";
            cmd.Parameters.AddWithValue("@e", DateTimeOffset.UtcNow.Add(ttl).ToString("O"));
            cmd.Parameters.AddWithValue("@r", resourceName); cmd.Parameters.AddWithValue("@t", token);
            return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false) > 0;
        }

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'leader_election',N'U') IS NULL
                CREATE TABLE leader_election (
                    resource_name NVARCHAR(500) PRIMARY KEY, instance_id NVARCHAR(500) NOT NULL,
                    lock_token NVARCHAR(100) NOT NULL, acquired_at NVARCHAR(50) NOT NULL, expires_at NVARCHAR(50) NOT NULL);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
