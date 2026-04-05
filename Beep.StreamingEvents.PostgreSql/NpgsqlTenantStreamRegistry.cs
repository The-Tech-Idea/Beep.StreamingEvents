using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="ITenantStreamRegistry"/>.</summary>
    public sealed class NpgsqlTenantStreamRegistry : ITenantStreamRegistry
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlTenantStreamRegistry(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlTenantStreamRegistry(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task RegisterAsync(TenantStreamContext context, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(context);
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO tenant_registry(tenant_id,tenant_name,is_active,created_at,quota_json)
                VALUES(@tid,@name,TRUE,@at,@quota)
                ON CONFLICT(tenant_id) DO UPDATE SET tenant_name=EXCLUDED.tenant_name,is_active=EXCLUDED.is_active,quota_json=EXCLUDED.quota_json;";
            cmd.Parameters.AddWithValue("@tid", context.TenantId); cmd.Parameters.AddWithValue("@name", context.TenantName ?? string.Empty);
            cmd.Parameters.AddWithValue("@at", context.CreatedAt.ToString("O"));
            cmd.Parameters.AddWithValue("@quota", context.Quota is not null ? JsonSerializer.Serialize(context.Quota) : (object)DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            await AppendLifecycleEventAsync(conn, context.TenantId, "Registered", context.TenantName, ct).ConfigureAwait(false);
        }

        public async Task<TenantStreamContext?> GetAsync(string tenantId, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT tenant_id,tenant_name,is_active,created_at,suspended_at,suspension_reason,quota_json FROM tenant_registry WHERE tenant_id=@tid;";
            cmd.Parameters.AddWithValue("@tid", tenantId);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            return await r.ReadAsync(ct).ConfigureAwait(false) ? ReadContext(r) : null;
        }

        public async Task<IReadOnlyList<TenantStreamContext>> ListActiveAsync(CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT tenant_id,tenant_name,is_active,created_at,suspended_at,suspension_reason,quota_json FROM tenant_registry WHERE is_active=TRUE;";
            var results = new List<TenantStreamContext>();
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false)) results.Add(ReadContext(r));
            return results;
        }

        public async Task SuspendAsync(string tenantId, string reason, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE tenant_registry SET is_active=FALSE,suspended_at=@sa,suspension_reason=@reason WHERE tenant_id=@tid;";
            cmd.Parameters.AddWithValue("@sa", DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("@reason", (object?)reason ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@tid", tenantId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            await AppendLifecycleEventAsync(conn, tenantId, "Suspended", reason, ct).ConfigureAwait(false);
        }

        public async Task ActivateAsync(string tenantId, CancellationToken ct = default)
            => await ChangeStatusAsync(tenantId, true, "Activated", ct).ConfigureAwait(false);

        public async Task RetireAsync(string tenantId, CancellationToken ct = default)
            => await ChangeStatusAsync(tenantId, false, "Retired", ct).ConfigureAwait(false);

        public async IAsyncEnumerable<TenantStreamEvent> StreamLifecycleEventsAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            long lastId = 0;
            while (!ct.IsCancellationRequested)
            {
                await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT event_id,tenant_id,event_type,reason,occurred_at FROM tenant_events WHERE event_id>@last ORDER BY event_id ASC LIMIT 50;";
                cmd.Parameters.AddWithValue("@last", lastId);
                await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                bool found = false;
                while (await r.ReadAsync(ct).ConfigureAwait(false))
                {
                    lastId = r.GetInt64(0); found = true;
                    yield return new TenantStreamEvent { TenantId=r.GetString(1), EventType=r.GetString(2),
                        Detail=r.IsDBNull(3)?null:r.GetString(3), OccurredAt=DateTimeOffset.Parse(r.GetString(4)) };
                }
                if (!found) await Task.Delay(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
            }
        }

        public async Task<bool> IsTenantActiveAsync(string tenantId, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM tenant_registry WHERE tenant_id=@tid AND status='Active' LIMIT 1;";
            cmd.Parameters.AddWithValue("@tid", tenantId);
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
        }

        private async Task ChangeStatusAsync(string tenantId, bool isActive, string eventType, CancellationToken ct)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE tenant_registry SET is_active=@active WHERE tenant_id=@tid;";
            cmd.Parameters.AddWithValue("@active", isActive); cmd.Parameters.AddWithValue("@tid", tenantId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            await AppendLifecycleEventAsync(conn, tenantId, eventType, null, ct).ConfigureAwait(false);
        }

        private static async Task AppendLifecycleEventAsync(NpgsqlConnection conn, string tenantId, string eventType, string? reason, CancellationToken ct)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO tenant_events(tenant_id,event_type,reason,occurred_at) VALUES(@tid,@et,@reason,@at);";
            cmd.Parameters.AddWithValue("@tid", tenantId); cmd.Parameters.AddWithValue("@et", eventType);
            cmd.Parameters.AddWithValue("@reason", (object?)reason ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        private static TenantStreamContext ReadContext(NpgsqlDataReader r) => new()
        {
            TenantId=r.GetString(0), TenantName=r.IsDBNull(1)?null:r.GetString(1),
            IsActive=r.GetBoolean(2), CreatedAt=DateTimeOffset.Parse(r.GetString(3)),
            SuspendedAt=r.IsDBNull(4)?null:DateTimeOffset.Parse(r.GetString(4)),
            SuspensionReason=r.IsDBNull(5)?null:r.GetString(5),
            Quota=r.IsDBNull(6)?null:JsonSerializer.Deserialize<TenantQuotaPolicy>(r.GetString(6))
        };

        private Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken ct)
        {
            var c = new NpgsqlConnection(_connectionString); return c.OpenAsync(ct).ContinueWith(_ => c, ct);
        }

        private async Task EnsureTablesAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS tenant_registry(
                tenant_id TEXT PRIMARY KEY, tenant_name TEXT, is_active BOOLEAN NOT NULL DEFAULT TRUE,
                created_at TEXT NOT NULL, suspended_at TEXT, suspension_reason TEXT, quota_json TEXT);
                CREATE TABLE IF NOT EXISTS tenant_events(
                event_id BIGSERIAL PRIMARY KEY, tenant_id TEXT NOT NULL,
                event_type TEXT NOT NULL, reason TEXT, occurred_at TEXT NOT NULL);
                CREATE INDEX IF NOT EXISTS IX_tenant_events_id ON tenant_events(event_id);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}



