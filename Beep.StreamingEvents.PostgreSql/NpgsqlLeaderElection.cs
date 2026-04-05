using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="ILeaderElection"/>.</summary>
    public sealed class NpgsqlLeaderElection : ILeaderElection
    {
        private readonly string _connectionString;
        private volatile bool _initialized;
        private readonly ConcurrentDictionary<string, string> _tokens = new(StringComparer.Ordinal);

        public NpgsqlLeaderElection(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlLeaderElection(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<bool> TryBecomeLeaderAsync(string resourceName, string instanceId, TimeSpan ttl, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            var token = Guid.NewGuid().ToString("N");
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct).ConfigureAwait(false);

            bool hasActiveLease = false;
            await using (var sel = conn.CreateCommand())
            {
                sel.Transaction = tx;
                sel.CommandText = "SELECT expires_at FROM leader_election WHERE resource_name=@r FOR UPDATE;";
                sel.Parameters.AddWithValue("@r", resourceName);
                await using var r = await sel.ExecuteReaderAsync(ct).ConfigureAwait(false);
                if (await r.ReadAsync(ct).ConfigureAwait(false))
                    hasActiveLease = now < DateTimeOffset.Parse(r.GetString(0));
            }
            if (hasActiveLease) { await tx.RollbackAsync(ct).ConfigureAwait(false); return false; }

            await using (var upsert = conn.CreateCommand())
            {
                upsert.Transaction = tx;
                upsert.CommandText = @"INSERT INTO leader_election(resource_name,instance_id,lock_token,acquired_at,expires_at)
                    VALUES(@r,@i,@tok,@a,@e)
                    ON CONFLICT(resource_name) DO UPDATE SET instance_id=EXCLUDED.instance_id,lock_token=EXCLUDED.lock_token,acquired_at=EXCLUDED.acquired_at,expires_at=EXCLUDED.expires_at;";
                upsert.Parameters.AddWithValue("@r", resourceName); upsert.Parameters.AddWithValue("@i", instanceId);
                upsert.Parameters.AddWithValue("@tok", token); upsert.Parameters.AddWithValue("@a", now.ToString("O"));
                upsert.Parameters.AddWithValue("@e", now.Add(ttl).ToString("O"));
                await upsert.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            await tx.CommitAsync(ct).ConfigureAwait(false);
            _tokens[$"{resourceName}|{instanceId}"] = token;
            return true;
        }

        public async Task ResignAsync(string resourceName, string instanceId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            if (!_tokens.TryGetValue($"{resourceName}|{instanceId}", out var token)) return;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM leader_election WHERE resource_name=@r AND lock_token=@t;";
            cmd.Parameters.AddWithValue("@r", resourceName); cmd.Parameters.AddWithValue("@t", token);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _tokens.TryRemove($"{resourceName}|{instanceId}", out _);
        }

        public async Task<string?> GetCurrentLeaderAsync(string resourceName, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT instance_id FROM leader_election WHERE resource_name=@r AND expires_at>@now;";
            cmd.Parameters.AddWithValue("@r", resourceName); cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O"));
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) as string;
        }

        public async Task<bool> IsLeaderAsync(string resourceName, string instanceId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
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
            if (!_tokens.TryGetValue($"{resourceName}|{instanceId}", out var token)) return false;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE leader_election SET expires_at=@e WHERE resource_name=@r AND lock_token=@t;";
            cmd.Parameters.AddWithValue("@e", DateTimeOffset.UtcNow.Add(ttl).ToString("O"));
            cmd.Parameters.AddWithValue("@r", resourceName); cmd.Parameters.AddWithValue("@t", token);
            return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false) > 0;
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
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS leader_election(
                resource_name TEXT PRIMARY KEY, instance_id TEXT NOT NULL,
                lock_token TEXT NOT NULL, acquired_at TEXT NOT NULL, expires_at TEXT NOT NULL);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
