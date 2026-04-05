using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="ITenantStreamRegistry"/>.</summary>
    public sealed class SqlServerTenantStreamRegistry : ITenantStreamRegistry
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerTenantStreamRegistry(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerTenantStreamRegistry(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task RegisterAsync(TenantStreamContext context, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(context);
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction();
            await using var cmd = conn.CreateCommand(); cmd.Transaction = tx;
            cmd.CommandText = @"IF NOT EXISTS(SELECT 1 FROM tenant_registry WHERE tenant_id=@id)
                INSERT INTO tenant_registry(tenant_id,tenant_name,is_active,created_at,quota_json)
                    VALUES(@id,@name,1,@at,@quota);";
            cmd.Parameters.AddWithValue("@id", context.TenantId);
            cmd.Parameters.AddWithValue("@name", context.TenantName ?? string.Empty);
            cmd.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("o"));
            cmd.Parameters.AddWithValue("@quota", context.Quota is not null ? JsonSerializer.Serialize(context.Quota) : (object)DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            await using var evtCmd = conn.CreateCommand(); evtCmd.Transaction = tx;
            evtCmd.CommandText = "INSERT INTO tenant_events(tenant_id,event_type,payload,occurred_at) VALUES(@id,@et,@payload,@at);";
            evtCmd.Parameters.AddWithValue("@id", context.TenantId); evtCmd.Parameters.AddWithValue("@et", "Registered");
            evtCmd.Parameters.AddWithValue("@payload", JsonSerializer.Serialize(context)); evtCmd.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("o"));
            await evtCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            tx.Commit();
        }

        public async Task<TenantStreamContext?> GetAsync(string tenantId, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT tenant_id,tenant_name,is_active,created_at,suspended_at,suspension_reason,quota_json FROM tenant_registry WHERE tenant_id=@id;";
            cmd.Parameters.AddWithValue("@id", tenantId);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            return await r.ReadAsync(ct).ConfigureAwait(false) ? ReadContext(r) : null;
        }

        public async Task<IReadOnlyList<TenantStreamContext>> ListActiveAsync(CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT tenant_id,tenant_name,is_active,created_at,suspended_at,suspension_reason,quota_json FROM tenant_registry WHERE is_active=1;";
            var results = new List<TenantStreamContext>();
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false)) results.Add(ReadContext(r));
            return results;
        }

        public async Task SuspendAsync(string tenantId, string reason, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE tenant_registry SET is_active=0,suspended_at=@at,suspension_reason=@reason WHERE tenant_id=@id;";
            cmd.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("o"));
            cmd.Parameters.AddWithValue("@reason", reason ?? string.Empty); cmd.Parameters.AddWithValue("@id", tenantId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task ActivateAsync(string tenantId, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE tenant_registry SET is_active=1,suspended_at=NULL,suspension_reason=NULL WHERE tenant_id=@id;";
            cmd.Parameters.AddWithValue("@id", tenantId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task RetireAsync(string tenantId, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE tenant_registry SET is_active=0 WHERE tenant_id=@id;";
            cmd.Parameters.AddWithValue("@id", tenantId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async IAsyncEnumerable<TenantStreamEvent> StreamLifecycleEventsAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            long lastId = 0;
            while (!ct.IsCancellationRequested)
            {
                await using var conn = OpenConnection();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT TOP(50) event_id,tenant_id,event_type,payload,occurred_at FROM tenant_events WHERE event_id>@last ORDER BY event_id ASC;";
                cmd.Parameters.AddWithValue("@last", lastId);
                await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                bool any = false;
                while (await r.ReadAsync(ct).ConfigureAwait(false))
                {
                    var eid = r.GetInt64(0); lastId = Math.Max(lastId, eid);
                    yield return new TenantStreamEvent { TenantId=r.GetString(1), EventType=r.GetString(2),
                        Detail=r.IsDBNull(3)?null:r.GetString(3), OccurredAt=DateTimeOffset.Parse(r.GetString(4)) };
                    any = true;
                }
                if (!any) await Task.Delay(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
            }
        }

        public async Task<bool> IsTenantActiveAsync(string tenantId, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT is_active FROM tenant_registry WHERE tenant_id=@id;";
            cmd.Parameters.AddWithValue("@id", tenantId);
            var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return result is not null && (bool)result;
        }

        private static TenantStreamContext ReadContext(SqlDataReader r) => new()
        {
            TenantId=r.GetString(0), TenantName=r.GetString(1), IsActive=r.GetBoolean(2),
            CreatedAt=DateTimeOffset.Parse(r.GetString(3)),
            SuspendedAt=r.IsDBNull(4)?null:DateTimeOffset.Parse(r.GetString(4)),
            SuspensionReason=r.IsDBNull(5)?null:r.GetString(5),
            Quota=r.IsDBNull(6)?null:JsonSerializer.Deserialize<TenantQuotaPolicy>(r.GetString(6))
        };

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTablesAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'tenant_registry',N'U') IS NULL
                CREATE TABLE tenant_registry (
                    tenant_id NVARCHAR(200) PRIMARY KEY, tenant_name NVARCHAR(500) NOT NULL,
                    is_active BIT NOT NULL, created_at NVARCHAR(50) NOT NULL,
                    suspended_at NVARCHAR(50) NULL, suspension_reason NVARCHAR(MAX) NULL, quota_json NVARCHAR(MAX) NULL);
                IF OBJECT_ID(N'tenant_events',N'U') IS NULL
                CREATE TABLE tenant_events (
                    event_id BIGINT IDENTITY(1,1) PRIMARY KEY, tenant_id NVARCHAR(200) NOT NULL,
                    event_type NVARCHAR(100) NOT NULL, payload NVARCHAR(MAX) NULL, occurred_at NVARCHAR(50) NOT NULL);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
