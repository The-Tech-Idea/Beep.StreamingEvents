using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="ISchemaRegistry"/>.</summary>
    public sealed class SqlServerSchemaRegistry : ISchemaRegistry
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerSchemaRegistry(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerSchemaRegistry(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<SchemaEntry> RegisterSchemaAsync(string subject, string definition, StreamSchemaFormat format, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            int nextVersion;
            await using (var vCmd = conn.CreateCommand())
            {
                vCmd.CommandText = "SELECT ISNULL(MAX(version),0)+1 FROM schema_registry WHERE subject=@subj;";
                vCmd.Parameters.AddWithValue("@subj", subject);
                nextVersion = (int)(long)(await vCmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
            }
            int schemaId;
            await using (var iCmd = conn.CreateCommand())
            {
                iCmd.CommandText = @"INSERT INTO schema_registry(subject,version,format,schema_definition,registered_at)
                    OUTPUT INSERTED.schema_id VALUES(@subj,@ver,@fmt,@def,@at);";
                iCmd.Parameters.AddWithValue("@subj", subject); iCmd.Parameters.AddWithValue("@ver", nextVersion);
                iCmd.Parameters.AddWithValue("@fmt", (int)format); iCmd.Parameters.AddWithValue("@def", definition);
                iCmd.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToString("o"));
                schemaId = (int)(await iCmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
            }
            return new SchemaEntry { SchemaId=schemaId, Subject=subject, Version=nextVersion, Format=format,
                SchemaDefinition=definition, RegisteredAt=DateTimeOffset.UtcNow };
        }

        public async Task<SchemaEntry?> GetSchemaByIdAsync(int id, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT schema_id,subject,version,format,schema_definition,registered_at FROM schema_registry WHERE schema_id=@id;";
            cmd.Parameters.AddWithValue("@id", id);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            return await r.ReadAsync(ct).ConfigureAwait(false) ? ReadEntry(r) : null;
        }

        public async Task<SchemaEntry?> GetLatestSchemaAsync(string subject, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT TOP(1) schema_id,subject,version,format,schema_definition,registered_at FROM schema_registry WHERE subject=@subj ORDER BY version DESC;";
            cmd.Parameters.AddWithValue("@subj", subject);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            return await r.ReadAsync(ct).ConfigureAwait(false) ? ReadEntry(r) : null;
        }

        public async Task<SchemaEntry?> GetSchemaByVersionAsync(string subject, int version, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT schema_id,subject,version,format,schema_definition,registered_at FROM schema_registry WHERE subject=@subj AND version=@ver;";
            cmd.Parameters.AddWithValue("@subj", subject); cmd.Parameters.AddWithValue("@ver", version);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            return await r.ReadAsync(ct).ConfigureAwait(false) ? ReadEntry(r) : null;
        }

        public async Task<IReadOnlyList<int>> ListVersionsAsync(string subject, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT version FROM schema_registry WHERE subject=@subj ORDER BY version ASC;";
            cmd.Parameters.AddWithValue("@subj", subject);
            var results = new List<int>();
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false)) results.Add(r.GetInt32(0));
            return results;
        }

        public async Task<SchemaValidationResult> CheckCompatibilityAsync(string subject, string definition, SchemaRegistryCompatibilityMode mode, CancellationToken ct = default)
        {
            var latest = await GetLatestSchemaAsync(subject, ct).ConfigureAwait(false);
            if (latest is null) return SchemaValidationResult.Compatible(mode);
            bool compatible = mode == SchemaRegistryCompatibilityMode.None || (latest.SchemaDefinition == definition);
            return compatible ? SchemaValidationResult.Compatible(mode) : SchemaValidationResult.Incompatible(mode, new[] { "Schema definition mismatch." });
        }

        public async Task DeleteSchemaAsync(string subject, int version, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM schema_registry WHERE subject=@subj AND version=@ver;";
            cmd.Parameters.AddWithValue("@subj", subject); cmd.Parameters.AddWithValue("@ver", version);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task SetCompatibilityModeAsync(string subject, SchemaRegistryCompatibilityMode mode, CancellationToken ct = default)
        {
            await EnsureTablesAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"MERGE schema_registry_compat AS t USING(VALUES(@subj,@mode)) AS s(subject,mode)
                ON t.subject=s.subject WHEN MATCHED THEN UPDATE SET compatibility_mode=s.mode
                WHEN NOT MATCHED THEN INSERT(subject,compatibility_mode) VALUES(s.subject,s.mode);";
            cmd.Parameters.AddWithValue("@subj", subject); cmd.Parameters.AddWithValue("@mode", (int)mode);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        private static SchemaEntry ReadEntry(SqlDataReader r) => new()
        {
            SchemaId=r.GetInt32(0), Subject=r.GetString(1), Version=r.GetInt32(2),
            Format=(StreamSchemaFormat)r.GetInt32(3), SchemaDefinition=r.GetString(4),
            RegisteredAt=DateTimeOffset.Parse(r.GetString(5))
        };

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTablesAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'schema_registry',N'U') IS NULL
                CREATE TABLE schema_registry (
                    schema_id INT IDENTITY(1,1) PRIMARY KEY, subject NVARCHAR(500) NOT NULL,
                    version INT NOT NULL, format INT NOT NULL, schema_definition NVARCHAR(MAX) NOT NULL,
                    registered_at NVARCHAR(50) NOT NULL,
                    CONSTRAINT UQ_schema_subject_version UNIQUE(subject,version));
                IF OBJECT_ID(N'schema_registry_compat',N'U') IS NULL
                CREATE TABLE schema_registry_compat (subject NVARCHAR(500) PRIMARY KEY, compatibility_mode INT NOT NULL);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
