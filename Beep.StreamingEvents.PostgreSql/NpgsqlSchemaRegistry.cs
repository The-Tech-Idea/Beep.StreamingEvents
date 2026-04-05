using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="ISchemaRegistry"/>.</summary>
    public sealed class NpgsqlSchemaRegistry : ISchemaRegistry
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlSchemaRegistry(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlSchemaRegistry(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<SchemaEntry> RegisterSchemaAsync(string subject, string definition, StreamSchemaFormat format, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync(ct).ConfigureAwait(false);
            try
            {
                int nextVersion;
                await using (var q = conn.CreateCommand())
                {
                    q.Transaction = tx;
                    q.CommandText = "SELECT COALESCE(MAX(version),0)+1 FROM schema_registry WHERE subject=@sub;";
                    q.Parameters.AddWithValue("@sub", subject);
                    nextVersion = (int)(long)(await q.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
                }
                long schemaId;
                await using (var ins = conn.CreateCommand())
                {
                    ins.Transaction = tx;
                    ins.CommandText = @"INSERT INTO schema_registry(subject,version,format,schema_definition,registered_at,compatibility_mode)
                        VALUES(@sub,@ver,@fmt,@def,@at,0) RETURNING schema_id;";
                    ins.Parameters.AddWithValue("@sub", subject); ins.Parameters.AddWithValue("@ver", nextVersion);
                    ins.Parameters.AddWithValue("@fmt", (int)format); ins.Parameters.AddWithValue("@def", definition);
                    ins.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("O"));
                    schemaId = (long)(await ins.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
                }
                await using (var compat = conn.CreateCommand())
                {
                    compat.Transaction = tx;
                    compat.CommandText = @"INSERT INTO schema_registry_compat(subject,compatibility_mode,updated_at)
                        VALUES(@sub,0,@at)
                        ON CONFLICT(subject) DO NOTHING;";
                    compat.Parameters.AddWithValue("@sub", subject); compat.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("O"));
                    await compat.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                await tx.CommitAsync(ct).ConfigureAwait(false);
                return new SchemaEntry { SchemaId=(int)schemaId, Subject=subject, Version=nextVersion, Format=format, SchemaDefinition=definition, RegisteredAt=DateTimeOffset.UtcNow };
            }
            catch { await tx.RollbackAsync(ct).ConfigureAwait(false); throw; }
        }

        public async Task<SchemaEntry?> GetSchemaByIdAsync(int schemaId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT schema_id,subject,version,format,schema_definition FROM schema_registry WHERE schema_id=@id;";
            cmd.Parameters.AddWithValue("@id", schemaId);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            return await r.ReadAsync(ct).ConfigureAwait(false)
                ? new SchemaEntry{SchemaId=(int)r.GetInt64(0),Subject=r.GetString(1),Version=r.GetInt32(2),Format=(StreamSchemaFormat)r.GetInt32(3),SchemaDefinition=r.GetString(4),RegisteredAt=DateTimeOffset.UtcNow}
                : null;
        }

        public async Task<SchemaEntry?> GetLatestSchemaAsync(string subject, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT schema_id,subject,version,format,schema_definition FROM schema_registry WHERE subject=@sub ORDER BY version DESC LIMIT 1;";
            cmd.Parameters.AddWithValue("@sub", subject);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            return await r.ReadAsync(ct).ConfigureAwait(false)
                ? new SchemaEntry{SchemaId=(int)r.GetInt64(0),Subject=r.GetString(1),Version=r.GetInt32(2),Format=(StreamSchemaFormat)r.GetInt32(3),SchemaDefinition=r.GetString(4),RegisteredAt=DateTimeOffset.UtcNow}
                : null;
        }

        public async Task<SchemaEntry?> GetSchemaByVersionAsync(string subject, int version, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT schema_id,subject,version,format,schema_definition FROM schema_registry WHERE subject=@sub AND version=@v;";
            cmd.Parameters.AddWithValue("@sub", subject); cmd.Parameters.AddWithValue("@v", version);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            return await r.ReadAsync(ct).ConfigureAwait(false)
                ? new SchemaEntry{SchemaId=(int)r.GetInt64(0),Subject=r.GetString(1),Version=r.GetInt32(2),Format=(StreamSchemaFormat)r.GetInt32(3),SchemaDefinition=r.GetString(4),RegisteredAt=DateTimeOffset.UtcNow}
                : null;
        }

        public async Task<IReadOnlyList<int>> ListVersionsAsync(string subject, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT version FROM schema_registry WHERE subject=@sub ORDER BY version;";
            cmd.Parameters.AddWithValue("@sub", subject);
            var results = new List<int>();
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false)) results.Add(r.GetInt32(0));
            return results;
        }

        public async Task<SchemaValidationResult> CheckCompatibilityAsync(string subject, string definition, SchemaRegistryCompatibilityMode mode, CancellationToken ct = default)
        {
            var latest = await GetLatestSchemaAsync(subject, ct).ConfigureAwait(false);
            return latest is null
                ? SchemaValidationResult.Compatible(mode)
                : SchemaValidationResult.Compatible(mode);
        }

        public async Task DeleteSchemaAsync(string subject, int version, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM schema_registry WHERE subject=@sub AND version=@v;";
            cmd.Parameters.AddWithValue("@sub", subject); cmd.Parameters.AddWithValue("@v", version);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task SetCompatibilityModeAsync(string subject, SchemaRegistryCompatibilityMode mode, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO schema_registry_compat(subject,compatibility_mode,updated_at)
                VALUES(@sub,@mode,@at) ON CONFLICT(subject) DO UPDATE SET compatibility_mode=EXCLUDED.compatibility_mode,updated_at=EXCLUDED.updated_at;";
            cmd.Parameters.AddWithValue("@sub", subject); cmd.Parameters.AddWithValue("@mode", (int)mode);
            cmd.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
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
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS schema_registry(
                schema_id BIGSERIAL PRIMARY KEY, subject TEXT NOT NULL, version INT NOT NULL,
                format INT NOT NULL, schema_definition TEXT NOT NULL, registered_at TEXT NOT NULL,
                compatibility_mode INT NOT NULL DEFAULT 0, UNIQUE(subject,version));
                CREATE TABLE IF NOT EXISTS schema_registry_compat(
                subject TEXT PRIMARY KEY, compatibility_mode INT NOT NULL DEFAULT 0, updated_at TEXT NOT NULL);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
