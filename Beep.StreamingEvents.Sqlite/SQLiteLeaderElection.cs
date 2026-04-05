using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="ILeaderElection"/> using a lease row per resource.
    /// Delegates lock semantics to raw SQL rather than <see cref="IDistributedLock"/>
    /// so a single round-trip can atomically attempt election.
    /// </summary>
    public sealed class SQLiteLeaderElection : ILeaderElection
    {
        private readonly string _connectionString;
        private bool _initialized;

        // Token bookkeeping for resign — stores lock token per resource+instanceId
        private readonly ConcurrentDictionary<string, string> _leaderTokens = new(StringComparer.Ordinal);

        public SQLiteLeaderElection(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteLeaderElection(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── ILeaderElection ───────────────────────────────────────────────────

        public async Task<bool> TryBecomeLeaderAsync(
            string resourceName, string instanceId, TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            var expiresAt = now.Add(ttl);
            var token = Guid.NewGuid().ToString("N");

            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction();

            // Check existing leader
            await using (var sel = conn.CreateCommand())
            {
                sel.Transaction = tx;
                sel.CommandText = "SELECT instance_id, lock_token, expires_at FROM leader_election WHERE resource_name = @r;";
                sel.Parameters.AddWithValue("@r", resourceName);

                await using var reader = await sel.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                if (reader.Read())
                {
                    var existingExpiry = DateTimeOffset.Parse(reader.GetString(2));
                    if (now < existingExpiry)
                    {
                        // Another instance is still leading
                        return false;
                    }
                }
            }

            // Upsert self as leader
            await using (var upsert = conn.CreateCommand())
            {
                upsert.Transaction = tx;
                upsert.CommandText = @"
                    INSERT INTO leader_election (resource_name, instance_id, lock_token, acquired_at, expires_at)
                    VALUES (@r, @i, @t, @a, @e)
                    ON CONFLICT(resource_name) DO UPDATE SET
                        instance_id = excluded.instance_id,
                        lock_token = excluded.lock_token,
                        acquired_at = excluded.acquired_at,
                        expires_at = excluded.expires_at;";
                upsert.Parameters.AddWithValue("@r", resourceName);
                upsert.Parameters.AddWithValue("@i", instanceId);
                upsert.Parameters.AddWithValue("@t", token);
                upsert.Parameters.AddWithValue("@a", now.ToString("O"));
                upsert.Parameters.AddWithValue("@e", expiresAt.ToString("O"));
                await upsert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            tx.Commit();
            _leaderTokens[$"{resourceName}:{instanceId}"] = token;
            return true;
        }

        public async Task ResignAsync(
            string resourceName, string instanceId,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM leader_election WHERE resource_name = @r AND instance_id = @i;";
            cmd.Parameters.AddWithValue("@r", resourceName);
            cmd.Parameters.AddWithValue("@i", instanceId);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            _leaderTokens.TryRemove($"{resourceName}:{instanceId}", out _);
        }

        public async Task<string> GetCurrentLeaderAsync(
            string resourceName,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT instance_id FROM leader_election WHERE resource_name = @r AND expires_at > @now;";
            cmd.Parameters.AddWithValue("@r", resourceName);
            cmd.Parameters.AddWithValue("@now", now.ToString("O"));
            var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return result as string;
        }

        public async Task<bool> IsLeaderAsync(
            string resourceName, string instanceId,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM leader_election WHERE resource_name = @r AND instance_id = @i AND expires_at > @now;";
            cmd.Parameters.AddWithValue("@r", resourceName);
            cmd.Parameters.AddWithValue("@i", instanceId);
            cmd.Parameters.AddWithValue("@now", now.ToString("O"));
            return await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) != null;
        }

        public async IAsyncEnumerable<LeadershipChangedEventArgs> WatchLeadershipAsync(
            string resourceName,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            string lastLeader = null;
            while (!cancellationToken.IsCancellationRequested)
            {
                var leader = await GetCurrentLeaderAsync(resourceName, cancellationToken).ConfigureAwait(false);
                if (leader != lastLeader)
                {
                    var prev = lastLeader == null ? LeadershipState.Unknown
                             : string.IsNullOrEmpty(lastLeader) ? LeadershipState.Following
                             : LeadershipState.Leading;
                    var next = string.IsNullOrEmpty(leader) ? LeadershipState.Following : LeadershipState.Leading;

                    yield return new LeadershipChangedEventArgs
                    {
                        PreviousState = prev,
                        NewState = next,
                        LeaderId = leader,
                        ResourceName = resourceName
                    };
                    lastLeader = leader;
                }

                await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task<bool> RenewLeadershipAsync(
            string resourceName, string instanceId, TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            var expiresAt = DateTimeOffset.UtcNow.Add(ttl);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE leader_election SET expires_at = @e WHERE resource_name = @r AND instance_id = @i;";
            cmd.Parameters.AddWithValue("@e", expiresAt.ToString("O"));
            cmd.Parameters.AddWithValue("@r", resourceName);
            cmd.Parameters.AddWithValue("@i", instanceId);
            return await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private SqliteConnection OpenConnection()
        {
            var conn = new SqliteConnection(_connectionString);
            conn.Open();
            return conn;
        }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS leader_election (
                    resource_name TEXT PRIMARY KEY,
                    instance_id   TEXT NOT NULL,
                    lock_token    TEXT NOT NULL,
                    acquired_at   TEXT NOT NULL,
                    expires_at    TEXT NOT NULL
                );";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
