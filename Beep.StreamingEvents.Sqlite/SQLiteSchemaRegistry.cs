using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="ISchemaRegistry"/> for durable schema version management.
    /// Tables: <c>schema_registry</c> (entries) and <c>schema_registry_compat</c> (per-subject compatibility mode).
    /// </summary>
    public sealed class SQLiteSchemaRegistry : ISchemaRegistry
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteSchemaRegistry(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteSchemaRegistry(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── ISchemaRegistry ───────────────────────────────────────────────────

        public async Task<SchemaEntry> RegisterSchemaAsync(
            string subject,
            string schemaDefinition,
            StreamSchemaFormat format,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(subject);
            ArgumentNullException.ThrowIfNull(schemaDefinition);

            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();

            // Idempotent: return existing if definition + format match
            using (var selCmd = conn.CreateCommand())
            {
                selCmd.CommandText = @"
                    SELECT schema_id, version, registered_at
                    FROM   schema_registry
                    WHERE  subject = @s AND schema_definition = @d AND format = @f
                    LIMIT 1";
                selCmd.Parameters.AddWithValue("@s", subject);
                selCmd.Parameters.AddWithValue("@d", schemaDefinition);
                selCmd.Parameters.AddWithValue("@f", (int)format);
                using var reader = await selCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    return new SchemaEntry
                    {
                        SchemaId         = reader.GetInt32(0),
                        Subject          = subject,
                        Version          = reader.GetInt32(1),
                        Format           = format,
                        SchemaDefinition = schemaDefinition,
                        RegisteredAt     = DateTimeOffset.Parse(reader.GetString(2))
                    };
                }
            }

            // Insert new version
            using var tx = conn.BeginTransaction();

            int nextVersion;
            using (var maxCmd = conn.CreateCommand())
            {
                maxCmd.Transaction = tx;
                maxCmd.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_registry WHERE subject = @s";
                maxCmd.Parameters.AddWithValue("@s", subject);
                nextVersion = Convert.ToInt32(await maxCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) + 1;
            }

            int schemaId;
            var now = DateTimeOffset.UtcNow;
            using (var insCmd = conn.CreateCommand())
            {
                insCmd.Transaction = tx;
                insCmd.CommandText = @"
                    INSERT INTO schema_registry (subject, version, format, schema_definition, registered_at)
                    VALUES (@s, @v, @f, @d, @t);
                    SELECT last_insert_rowid();";
                insCmd.Parameters.AddWithValue("@s", subject);
                insCmd.Parameters.AddWithValue("@v", nextVersion);
                insCmd.Parameters.AddWithValue("@f", (int)format);
                insCmd.Parameters.AddWithValue("@d", schemaDefinition);
                insCmd.Parameters.AddWithValue("@t", now.ToString("O"));
                schemaId = Convert.ToInt32(await insCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
            }

            tx.Commit();

            return new SchemaEntry
            {
                SchemaId         = schemaId,
                Subject          = subject,
                Version          = nextVersion,
                Format           = format,
                SchemaDefinition = schemaDefinition,
                RegisteredAt     = now
            };
        }

        public async Task<SchemaEntry?> GetSchemaByIdAsync(int schemaId, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT subject, version, format, schema_definition, registered_at FROM schema_registry WHERE schema_id = @id";
            cmd.Parameters.AddWithValue("@id", schemaId);
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;
            return ReadEntry(reader, schemaId);
        }

        public async Task<SchemaEntry?> GetLatestSchemaAsync(string subject, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT schema_id, version, format, schema_definition, registered_at
                FROM   schema_registry
                WHERE  subject = @s
                ORDER  BY version DESC
                LIMIT  1";
            cmd.Parameters.AddWithValue("@s", subject);
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;
            return new SchemaEntry
            {
                SchemaId         = reader.GetInt32(0),
                Subject          = subject,
                Version          = reader.GetInt32(1),
                Format           = (StreamSchemaFormat)reader.GetInt32(2),
                SchemaDefinition = reader.GetString(3),
                RegisteredAt     = DateTimeOffset.Parse(reader.GetString(4))
            };
        }

        public async Task<SchemaEntry?> GetSchemaByVersionAsync(
            string subject, int version, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT schema_id, format, schema_definition, registered_at
                FROM   schema_registry
                WHERE  subject = @s AND version = @v";
            cmd.Parameters.AddWithValue("@s", subject);
            cmd.Parameters.AddWithValue("@v", version);
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;
            return new SchemaEntry
            {
                SchemaId         = reader.GetInt32(0),
                Subject          = subject,
                Version          = version,
                Format           = (StreamSchemaFormat)reader.GetInt32(1),
                SchemaDefinition = reader.GetString(2),
                RegisteredAt     = DateTimeOffset.Parse(reader.GetString(3))
            };
        }

        public async Task<IReadOnlyList<int>> ListVersionsAsync(string subject, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT version FROM schema_registry WHERE subject = @s ORDER BY version";
            cmd.Parameters.AddWithValue("@s", subject);
            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var list = new List<int>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                list.Add(reader.GetInt32(0));
            return list.AsReadOnly();
        }

        public async Task<SchemaValidationResult> CheckCompatibilityAsync(
            string subject,
            string schemaDefinition,
            SchemaRegistryCompatibilityMode mode,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();

            // Load existing schemas for subject
            var existing = new List<SchemaEntry>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT schema_id, version, format, schema_definition, registered_at
                    FROM   schema_registry
                    WHERE  subject = @s
                    ORDER  BY version";
                cmd.Parameters.AddWithValue("@s", subject);
                using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    existing.Add(new SchemaEntry
                    {
                        SchemaId         = reader.GetInt32(0),
                        Subject          = subject,
                        Version          = reader.GetInt32(1),
                        Format           = (StreamSchemaFormat)reader.GetInt32(2),
                        SchemaDefinition = reader.GetString(3),
                        RegisteredAt     = DateTimeOffset.Parse(reader.GetString(4))
                    });
                }
            }

            if (existing.Count == 0)
                return SchemaValidationResult.Compatible(mode);

            var toCheck = mode is SchemaRegistryCompatibilityMode.BackwardTransitive
                                 or SchemaRegistryCompatibilityMode.ForwardTransitive
                                 or SchemaRegistryCompatibilityMode.FullTransitive
                ? existing
                : new List<SchemaEntry> { existing[^1] };

            var violations = new List<string>();

            foreach (var entry in toCheck)
            {
                if (entry.Format != StreamSchemaFormat.Json)
                    continue;

                if (mode is SchemaRegistryCompatibilityMode.Backward
                           or SchemaRegistryCompatibilityMode.Full
                           or SchemaRegistryCompatibilityMode.BackwardTransitive
                           or SchemaRegistryCompatibilityMode.FullTransitive)
                {
                    var existingRequired = ExtractRequiredFields(entry.SchemaDefinition);
                    var newProps          = ExtractProperties(schemaDefinition);
                    foreach (var req in existingRequired)
                    {
                        if (!newProps.Contains(req))
                            violations.Add($"Backward-compat violation (v{entry.Version}): required field '{req}' was removed.");
                    }
                }

                if (mode is SchemaRegistryCompatibilityMode.Forward
                           or SchemaRegistryCompatibilityMode.Full
                           or SchemaRegistryCompatibilityMode.ForwardTransitive
                           or SchemaRegistryCompatibilityMode.FullTransitive)
                {
                    var newRequired   = ExtractRequiredFields(schemaDefinition);
                    var existingProps = ExtractProperties(entry.SchemaDefinition);
                    foreach (var req in newRequired)
                    {
                        if (!existingProps.Contains(req))
                            violations.Add($"Forward-compat violation (v{entry.Version}): new required field '{req}' is absent in existing schema.");
                    }
                }
            }

            return violations.Count == 0
                ? SchemaValidationResult.Compatible(mode)
                : SchemaValidationResult.Incompatible(mode, violations.AsReadOnly());
        }

        public async Task DeleteSchemaAsync(string subject, int version, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM schema_registry WHERE subject = @s AND version = @v";
            cmd.Parameters.AddWithValue("@s", subject);
            cmd.Parameters.AddWithValue("@v", version);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task SetCompatibilityModeAsync(
            string subject,
            SchemaRegistryCompatibilityMode mode,
            CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO schema_registry_compat (subject, mode)
                VALUES (@s, @m)
                ON CONFLICT(subject) DO UPDATE SET mode = excluded.mode";
            cmd.Parameters.AddWithValue("@s", subject);
            cmd.Parameters.AddWithValue("@m", (int)mode);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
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
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS schema_registry (
                    schema_id         INTEGER PRIMARY KEY AUTOINCREMENT,
                    subject           TEXT    NOT NULL,
                    version           INTEGER NOT NULL,
                    format            INTEGER NOT NULL,
                    schema_definition TEXT    NOT NULL,
                    registered_at     TEXT    NOT NULL,
                    UNIQUE(subject, version)
                );
                CREATE INDEX IF NOT EXISTS idx_schema_subject ON schema_registry(subject);

                CREATE TABLE IF NOT EXISTS schema_registry_compat (
                    subject TEXT PRIMARY KEY,
                    mode    INTEGER NOT NULL
                );";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }

        private static SchemaEntry ReadEntry(SqliteDataReader reader, int schemaId) => new()
        {
            SchemaId         = schemaId,
            Subject          = reader.GetString(0),
            Version          = reader.GetInt32(1),
            Format           = (StreamSchemaFormat)reader.GetInt32(2),
            SchemaDefinition = reader.GetString(3),
            RegisteredAt     = DateTimeOffset.Parse(reader.GetString(4))
        };

        private static HashSet<string> ExtractRequiredFields(string schemaJson)
        {
            try
            {
                using var doc = JsonDocument.Parse(schemaJson);
                if (doc.RootElement.TryGetProperty("required", out var arr) && arr.ValueKind == JsonValueKind.Array)
                    return new HashSet<string>(arr.EnumerateArray().Select(e => e.GetString()!), StringComparer.Ordinal);
            }
            catch { /* ignore parse errors */ }
            return new HashSet<string>();
        }

        private static HashSet<string> ExtractProperties(string schemaJson)
        {
            try
            {
                using var doc = JsonDocument.Parse(schemaJson);
                if (doc.RootElement.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object)
                    return new HashSet<string>(props.EnumerateObject().Select(p => p.Name), StringComparer.Ordinal);
            }
            catch { /* ignore parse errors */ }
            return new HashSet<string>();
        }
    }
}
