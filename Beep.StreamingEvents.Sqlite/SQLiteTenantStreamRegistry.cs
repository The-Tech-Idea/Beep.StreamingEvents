using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="ITenantStreamRegistry"/> with lifecycle event audit trail.
    /// </summary>
    public sealed class SQLiteTenantStreamRegistry : ITenantStreamRegistry
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteTenantStreamRegistry(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteTenantStreamRegistry(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── ITenantStreamRegistry ─────────────────────────────────────────────

        public async Task RegisterAsync(TenantStreamContext context, CancellationToken ct = default)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));
            await EnsureTableAsync(ct).ConfigureAwait(false);

            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction();

            // Idempotent: INSERT OR IGNORE
            await using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
                    INSERT OR IGNORE INTO tenant_registry
                        (tenant_id, tenant_name, is_active, created_at, suspended_at, suspension_reason, quota_json)
                    VALUES (@id, @name, @active, @created, @sus, @reason, @quota);";
                cmd.Parameters.AddWithValue("@id", context.TenantId);
                cmd.Parameters.AddWithValue("@name", (object?)context.TenantName ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@active", context.IsActive ? 1 : 0);
                cmd.Parameters.AddWithValue("@created", context.CreatedAt.ToString("O"));
                cmd.Parameters.AddWithValue("@sus", context.SuspendedAt.HasValue ? context.SuspendedAt.Value.ToString("O") : (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@reason", (object?)context.SuspensionReason ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@quota", JsonSerializer.Serialize(context.Quota));

                var rows = await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                if (rows > 0)
                    await InsertEventAsync(conn, tx, context.TenantId, TenantStreamEvent.Types.Registered, context.TenantName, ct).ConfigureAwait(false);
            }

            tx.Commit();
        }

        public async Task<TenantStreamContext?> GetAsync(string tenantId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT tenant_id, tenant_name, is_active, created_at, suspended_at, suspension_reason, quota_json FROM tenant_registry WHERE tenant_id = @id;";
            cmd.Parameters.AddWithValue("@id", tenantId);

            await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            return reader.Read() ? ReadContext(reader) : null;
        }

        public async Task<IReadOnlyList<TenantStreamContext>> ListActiveAsync(CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT tenant_id, tenant_name, is_active, created_at, suspended_at, suspension_reason, quota_json FROM tenant_registry WHERE is_active = 1;";

            var list = new List<TenantStreamContext>();
            await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (reader.Read())
                list.Add(ReadContext(reader));
            return list;
        }

        public async Task SuspendAsync(string tenantId, string reason, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction();

            await using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
                    UPDATE tenant_registry SET is_active = 0, suspended_at = @sus, suspension_reason = @reason
                    WHERE tenant_id = @id;";
                cmd.Parameters.AddWithValue("@sus", DateTimeOffset.UtcNow.ToString("O"));
                cmd.Parameters.AddWithValue("@reason", (object?)reason ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@id", tenantId);
                var rows = await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                if (rows > 0)
                    await InsertEventAsync(conn, tx, tenantId, TenantStreamEvent.Types.Suspended, reason, ct).ConfigureAwait(false);
            }

            tx.Commit();
        }

        public async Task ActivateAsync(string tenantId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction();

            await using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE tenant_registry SET is_active = 1, suspended_at = NULL, suspension_reason = NULL WHERE tenant_id = @id;";
                cmd.Parameters.AddWithValue("@id", tenantId);
                var rows = await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                if (rows > 0)
                    await InsertEventAsync(conn, tx, tenantId, TenantStreamEvent.Types.Activated, null, ct).ConfigureAwait(false);
            }

            tx.Commit();
        }

        public async Task RetireAsync(string tenantId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction();

            await using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "DELETE FROM tenant_registry WHERE tenant_id = @id;";
                cmd.Parameters.AddWithValue("@id", tenantId);
                var rows = await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                if (rows > 0)
                    await InsertEventAsync(conn, tx, tenantId, TenantStreamEvent.Types.Retired, null, ct).ConfigureAwait(false);
            }

            tx.Commit();
        }

        public async IAsyncEnumerable<TenantStreamEvent> StreamLifecycleEventsAsync(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            long lastId = 0;

            while (!ct.IsCancellationRequested)
            {
                await using var conn = OpenConnection();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT id, tenant_id, event_type, occurred_at, detail FROM tenant_events WHERE id > @last ORDER BY id;";
                cmd.Parameters.AddWithValue("@last", lastId);

                await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while (reader.Read())
                {
                    lastId = reader.GetInt64(0);
                    yield return new TenantStreamEvent
                    {
                        TenantId = reader.GetString(1),
                        EventType = reader.GetString(2),
                        OccurredAt = DateTimeOffset.Parse(reader.GetString(3)),
                        Detail = reader.IsDBNull(4) ? null : reader.GetString(4)
                    };
                }

                await Task.Delay(500, ct).ConfigureAwait(false);
            }
        }

        public async Task<bool> IsTenantActiveAsync(string tenantId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM tenant_registry WHERE tenant_id = @id AND is_active = 1;";
            cmd.Parameters.AddWithValue("@id", tenantId);
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) != null;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static TenantStreamContext ReadContext(SqliteDataReader reader)
        {
            return new TenantStreamContext
            {
                TenantId = reader.GetString(0),
                TenantName = reader.IsDBNull(1) ? null : reader.GetString(1),
                IsActive = reader.GetInt32(2) == 1,
                CreatedAt = DateTimeOffset.Parse(reader.GetString(3)),
                SuspendedAt = reader.IsDBNull(4) ? null : DateTimeOffset.Parse(reader.GetString(4)),
                SuspensionReason = reader.IsDBNull(5) ? null : reader.GetString(5),
                Quota = reader.IsDBNull(6) ? TenantQuotaPolicy.Default : JsonSerializer.Deserialize<TenantQuotaPolicy>(reader.GetString(6)) ?? TenantQuotaPolicy.Default
            };
        }

        private static async Task InsertEventAsync(SqliteConnection conn, SqliteTransaction tx,
            string tenantId, string eventType, string? detail, CancellationToken ct)
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO tenant_events (tenant_id, event_type, occurred_at, detail)
                VALUES (@id, @type, @at, @detail);";
            cmd.Parameters.AddWithValue("@id", tenantId);
            cmd.Parameters.AddWithValue("@type", eventType);
            cmd.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("@detail", (object?)detail ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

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
                CREATE TABLE IF NOT EXISTS tenant_registry (
                    tenant_id         TEXT PRIMARY KEY,
                    tenant_name       TEXT,
                    is_active         INTEGER NOT NULL DEFAULT 1,
                    created_at        TEXT NOT NULL,
                    suspended_at      TEXT,
                    suspension_reason TEXT,
                    quota_json        TEXT
                );
                CREATE TABLE IF NOT EXISTS tenant_events (
                    id          INTEGER PRIMARY KEY AUTOINCREMENT,
                    tenant_id   TEXT NOT NULL,
                    event_type  TEXT NOT NULL,
                    occurred_at TEXT NOT NULL,
                    detail      TEXT
                );
                CREATE INDEX IF NOT EXISTS idx_tenant_events_tenant ON tenant_events (tenant_id, id);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
