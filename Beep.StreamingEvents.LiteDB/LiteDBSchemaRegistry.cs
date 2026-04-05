using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="ISchemaRegistry"/> for durable schema version management.
    /// Collections: <c>_schema_registry</c> and <c>_schema_registry_compat</c>.
    /// </summary>
    public sealed class LiteDBSchemaRegistry : ISchemaRegistry
    {
        private sealed class SchemaDoc
        {
            [BsonId(true)]
            public int SchemaId { get; set; }
            public string Subject { get; set; } = "";
            public int Version { get; set; }
            public int Format { get; set; }
            public string SchemaDefinition { get; set; } = "";
            public string RegisteredAt { get; set; } = "";
        }

        private sealed class CompatDoc
        {
            [BsonId]
            public string Subject { get; set; } = "";
            public int Mode { get; set; }
        }

        private readonly LiteDatabase _db;
        private readonly ILiteCollection<SchemaDoc> _schemas;
        private readonly ILiteCollection<CompatDoc> _compat;

        public LiteDBSchemaRegistry(BeepStreamConfigFile config)
        {
            var connStr = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                          ?? "Filename=beep_stream.db;Connection=shared";
            _db = new LiteDatabase(connStr);
            _schemas = _db.GetCollection<SchemaDoc>("_schema_registry");
            _schemas.EnsureIndex(x => x.Subject);
            _compat = _db.GetCollection<CompatDoc>("_schema_registry_compat");
        }

        public LiteDBSchemaRegistry(LiteDatabase db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _schemas = _db.GetCollection<SchemaDoc>("_schema_registry");
            _schemas.EnsureIndex(x => x.Subject);
            _compat = _db.GetCollection<CompatDoc>("_schema_registry_compat");
        }

        // ── ISchemaRegistry ───────────────────────────────────────────────────

        public Task<SchemaEntry> RegisterSchemaAsync(
            string subject,
            string schemaDefinition,
            StreamSchemaFormat format,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(subject);
            ArgumentNullException.ThrowIfNull(schemaDefinition);

            // Idempotent: return existing if definition + format match
            var existing = _schemas.FindOne(d =>
                d.Subject == subject && d.SchemaDefinition == schemaDefinition && d.Format == (int)format);
            if (existing is not null)
                return Task.FromResult(ToEntry(existing));

            var maxVersion = _schemas.Find(d => d.Subject == subject)
                .Select(d => d.Version)
                .DefaultIfEmpty(0)
                .Max();

            var doc = new SchemaDoc
            {
                Subject          = subject,
                Version          = maxVersion + 1,
                Format           = (int)format,
                SchemaDefinition = schemaDefinition,
                RegisteredAt     = DateTimeOffset.UtcNow.ToString("O")
            };
            _schemas.Insert(doc);
            return Task.FromResult(ToEntry(doc));
        }

        public Task<SchemaEntry?> GetSchemaByIdAsync(int schemaId, CancellationToken cancellationToken = default)
        {
            var doc = _schemas.FindById(schemaId);
            return Task.FromResult(doc is not null ? ToEntry(doc) : (SchemaEntry?)null);
        }

        public Task<SchemaEntry?> GetLatestSchemaAsync(string subject, CancellationToken cancellationToken = default)
        {
            var doc = _schemas.Find(d => d.Subject == subject)
                .OrderByDescending(d => d.Version)
                .FirstOrDefault();
            return Task.FromResult(doc is not null ? ToEntry(doc) : (SchemaEntry?)null);
        }

        public Task<SchemaEntry?> GetSchemaByVersionAsync(
            string subject, int version, CancellationToken cancellationToken = default)
        {
            var doc = _schemas.FindOne(d => d.Subject == subject && d.Version == version);
            return Task.FromResult(doc is not null ? ToEntry(doc) : (SchemaEntry?)null);
        }

        public Task<IReadOnlyList<int>> ListVersionsAsync(string subject, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<int> result = _schemas.Find(d => d.Subject == subject)
                .Select(d => d.Version)
                .OrderBy(v => v)
                .ToList()
                .AsReadOnly();
            return Task.FromResult(result);
        }

        public Task<SchemaValidationResult> CheckCompatibilityAsync(
            string subject,
            string schemaDefinition,
            SchemaRegistryCompatibilityMode mode,
            CancellationToken cancellationToken = default)
        {
            var allDocs = _schemas.Find(d => d.Subject == subject)
                .OrderBy(d => d.Version)
                .ToList();

            if (allDocs.Count == 0)
                return Task.FromResult(SchemaValidationResult.Compatible(mode));

            var toCheck = mode is SchemaRegistryCompatibilityMode.BackwardTransitive
                                 or SchemaRegistryCompatibilityMode.ForwardTransitive
                                 or SchemaRegistryCompatibilityMode.FullTransitive
                ? allDocs
                : new List<SchemaDoc> { allDocs[^1] };

            var violations = new List<string>();

            foreach (var entry in toCheck)
            {
                if ((StreamSchemaFormat)entry.Format != StreamSchemaFormat.Json)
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

            return Task.FromResult(violations.Count == 0
                ? SchemaValidationResult.Compatible(mode)
                : SchemaValidationResult.Incompatible(mode, violations.AsReadOnly()));
        }

        public Task DeleteSchemaAsync(string subject, int version, CancellationToken cancellationToken = default)
        {
            _schemas.DeleteMany(d => d.Subject == subject && d.Version == version);
            return Task.CompletedTask;
        }

        public Task SetCompatibilityModeAsync(
            string subject,
            SchemaRegistryCompatibilityMode mode,
            CancellationToken cancellationToken = default)
        {
            _compat.Upsert(new CompatDoc { Subject = subject, Mode = (int)mode });
            return Task.CompletedTask;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static SchemaEntry ToEntry(SchemaDoc doc) => new()
        {
            SchemaId         = doc.SchemaId,
            Subject          = doc.Subject,
            Version          = doc.Version,
            Format           = (StreamSchemaFormat)doc.Format,
            SchemaDefinition = doc.SchemaDefinition,
            RegisteredAt     = DateTimeOffset.Parse(doc.RegisteredAt)
        };

        private static HashSet<string> ExtractRequiredFields(string schemaJson)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(schemaJson);
                if (doc.RootElement.TryGetProperty("required", out var arr) &&
                    arr.ValueKind == System.Text.Json.JsonValueKind.Array)
                    return new HashSet<string>(
                        arr.EnumerateArray().Select(e => e.GetString()!), StringComparer.Ordinal);
            }
            catch { /* ignore */ }
            return new HashSet<string>();
        }

        private static HashSet<string> ExtractProperties(string schemaJson)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(schemaJson);
                if (doc.RootElement.TryGetProperty("properties", out var props) &&
                    props.ValueKind == System.Text.Json.JsonValueKind.Object)
                    return new HashSet<string>(
                        props.EnumerateObject().Select(p => p.Name), StringComparer.Ordinal);
            }
            catch { /* ignore */ }
            return new HashSet<string>();
        }
    }
}
