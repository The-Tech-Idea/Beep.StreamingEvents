using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-backed <see cref="ISchemaRegistry"/>.
    /// Layout: <c>{dataDir}/schemas/{subject}/{version:D6}.json</c> and
    /// <c>{dataDir}/schema_compat/{subject}.json</c>.
    /// </summary>
    public sealed class FileSchemaRegistry : ISchemaRegistry
    {
        private readonly string _schemasDir;
        private readonly string _compatDir;
        private int _nextId;

        public FileSchemaRegistry(BeepStreamConfigFile config)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _schemasDir = Path.Combine(dataDir, "schemas");
            _compatDir  = Path.Combine(dataDir, "schema_compat");
            Directory.CreateDirectory(_schemasDir);
            Directory.CreateDirectory(_compatDir);
            _nextId = ScanMaxId() + 1;
        }

        public FileSchemaRegistry(string dataDir)
        {
            _schemasDir = Path.Combine(dataDir, "schemas");
            _compatDir  = Path.Combine(dataDir, "schema_compat");
            Directory.CreateDirectory(_schemasDir);
            Directory.CreateDirectory(_compatDir);
            _nextId = ScanMaxId() + 1;
        }

        // ── Internal doc ──────────────────────────────────────────────────────

        private sealed class SchemaDoc
        {
            public int SchemaId { get; set; }
            public string Subject { get; set; } = "";
            public int Version { get; set; }
            public int Format { get; set; }
            public string SchemaDefinition { get; set; } = "";
            public string RegisteredAt { get; set; } = "";
        }

        private sealed class CompatDoc
        {
            public int Mode { get; set; }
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

            var subjectDir = SubjectDir(subject);
            Directory.CreateDirectory(subjectDir);

            // Idempotent: check existing
            foreach (var file in Directory.GetFiles(subjectDir, "*.json"))
            {
                var doc = await ReadDocAsync<SchemaDoc>(file, cancellationToken).ConfigureAwait(false);
                if (doc is not null && doc.SchemaDefinition == schemaDefinition && doc.Format == (int)format)
                    return ToEntry(doc);
            }

            var existingCount = Directory.GetFiles(subjectDir, "*.json").Length;
            var newVersion = existingCount + 1;
            var newId = Interlocked.Increment(ref _nextId) - 1;

            var entry = new SchemaDoc
            {
                SchemaId         = newId,
                Subject          = subject,
                Version          = newVersion,
                Format           = (int)format,
                SchemaDefinition = schemaDefinition,
                RegisteredAt     = DateTimeOffset.UtcNow.ToString("O")
            };

            await WriteDocAsync(Path.Combine(subjectDir, $"{newVersion:D6}.json"), entry, cancellationToken).ConfigureAwait(false);
            return ToEntry(entry);
        }

        public async Task<SchemaEntry?> GetSchemaByIdAsync(int schemaId, CancellationToken cancellationToken = default)
        {
            foreach (var subDir in SafeGetDirectories(_schemasDir))
            {
                foreach (var file in Directory.GetFiles(subDir, "*.json"))
                {
                    var doc = await ReadDocAsync<SchemaDoc>(file, cancellationToken).ConfigureAwait(false);
                    if (doc?.SchemaId == schemaId)
                        return ToEntry(doc);
                }
            }
            return null;
        }

        public async Task<SchemaEntry?> GetLatestSchemaAsync(string subject, CancellationToken cancellationToken = default)
        {
            var subjectDir = SubjectDir(subject);
            if (!Directory.Exists(subjectDir)) return null;

            var files = Directory.GetFiles(subjectDir, "*.json").OrderByDescending(f => f).ToArray();
            if (files.Length == 0) return null;

            var doc = await ReadDocAsync<SchemaDoc>(files[0], cancellationToken).ConfigureAwait(false);
            return doc is not null ? ToEntry(doc) : null;
        }

        public async Task<SchemaEntry?> GetSchemaByVersionAsync(
            string subject, int version, CancellationToken cancellationToken = default)
        {
            var path = Path.Combine(SubjectDir(subject), $"{version:D6}.json");
            if (!File.Exists(path)) return null;
            var doc = await ReadDocAsync<SchemaDoc>(path, cancellationToken).ConfigureAwait(false);
            return doc is not null ? ToEntry(doc) : null;
        }

        public Task<IReadOnlyList<int>> ListVersionsAsync(string subject, CancellationToken cancellationToken = default)
        {
            var subjectDir = SubjectDir(subject);
            if (!Directory.Exists(subjectDir))
                return Task.FromResult<IReadOnlyList<int>>(Array.Empty<int>());

            IReadOnlyList<int> versions = Directory.GetFiles(subjectDir, "*.json")
                .Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f), out var v) ? v : 0)
                .Where(v => v > 0)
                .OrderBy(v => v)
                .ToList()
                .AsReadOnly();

            return Task.FromResult(versions);
        }

        public async Task<SchemaValidationResult> CheckCompatibilityAsync(
            string subject,
            string schemaDefinition,
            SchemaRegistryCompatibilityMode mode,
            CancellationToken cancellationToken = default)
        {
            var subjectDir = SubjectDir(subject);
            if (!Directory.Exists(subjectDir))
                return SchemaValidationResult.Compatible(mode);

            var allDocs = new List<SchemaDoc>();
            foreach (var file in Directory.GetFiles(subjectDir, "*.json").OrderBy(f => f))
            {
                var doc = await ReadDocAsync<SchemaDoc>(file, cancellationToken).ConfigureAwait(false);
                if (doc is not null) allDocs.Add(doc);
            }

            if (allDocs.Count == 0)
                return SchemaValidationResult.Compatible(mode);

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
                        if (!newProps.Contains(req))
                            violations.Add($"Backward-compat violation (v{entry.Version}): required field '{req}' was removed.");
                }

                if (mode is SchemaRegistryCompatibilityMode.Forward
                           or SchemaRegistryCompatibilityMode.Full
                           or SchemaRegistryCompatibilityMode.ForwardTransitive
                           or SchemaRegistryCompatibilityMode.FullTransitive)
                {
                    var newRequired   = ExtractRequiredFields(schemaDefinition);
                    var existingProps = ExtractProperties(entry.SchemaDefinition);
                    foreach (var req in newRequired)
                        if (!existingProps.Contains(req))
                            violations.Add($"Forward-compat violation (v{entry.Version}): new required field '{req}' is absent in existing schema.");
                }
            }

            return violations.Count == 0
                ? SchemaValidationResult.Compatible(mode)
                : SchemaValidationResult.Incompatible(mode, violations.AsReadOnly());
        }

        public Task DeleteSchemaAsync(string subject, int version, CancellationToken cancellationToken = default)
        {
            var path = Path.Combine(SubjectDir(subject), $"{version:D6}.json");
            if (File.Exists(path)) File.Delete(path);
            return Task.CompletedTask;
        }

        public async Task SetCompatibilityModeAsync(
            string subject,
            SchemaRegistryCompatibilityMode mode,
            CancellationToken cancellationToken = default)
        {
            var path = Path.Combine(_compatDir, $"{Sanitize(subject)}.json");
            await WriteDocAsync(path, new CompatDoc { Mode = (int)mode }, cancellationToken).ConfigureAwait(false);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string SubjectDir(string subject) =>
            Path.Combine(_schemasDir, Sanitize(subject));

        private static string Sanitize(string name) =>
            CrossPlatformPath.SanitizeName(name);

        private int ScanMaxId()
        {
            int max = 0;
            if (!Directory.Exists(_schemasDir)) return max;
            foreach (var subDir in Directory.GetDirectories(_schemasDir))
            {
                foreach (var file in Directory.GetFiles(subDir, "*.json"))
                {
                    try
                    {
                        var json = File.ReadAllText(file);
                        var doc = JsonSerializer.Deserialize<SchemaDoc>(json);
                        if (doc is not null && doc.SchemaId > max) max = doc.SchemaId;
                    }
                    catch { /* skip corrupt */ }
                }
            }
            return max;
        }

        private static string[] SafeGetDirectories(string path) =>
            Directory.Exists(path) ? Directory.GetDirectories(path) : Array.Empty<string>();

        private static SchemaEntry ToEntry(SchemaDoc doc) => new()
        {
            SchemaId         = doc.SchemaId,
            Subject          = doc.Subject,
            Version          = doc.Version,
            Format           = (StreamSchemaFormat)doc.Format,
            SchemaDefinition = doc.SchemaDefinition,
            RegisteredAt     = DateTimeOffset.Parse(doc.RegisteredAt)
        };

        private static async Task<T?> ReadDocAsync<T>(string path, CancellationToken ct) where T : class
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
                return await JsonSerializer.DeserializeAsync<T>(stream, cancellationToken: ct).ConfigureAwait(false);
            }
            catch { return null; }
        }

        private static async Task WriteDocAsync<T>(string path, T doc, CancellationToken ct)
        {
            var tmp = path + ".tmp";
            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, doc, cancellationToken: ct).ConfigureAwait(false);
            }
            File.Move(tmp, path, overwrite: true);
        }

        private static HashSet<string> ExtractRequiredFields(string schemaJson)
        {
            try
            {
                using var doc = JsonDocument.Parse(schemaJson);
                if (doc.RootElement.TryGetProperty("required", out var arr) && arr.ValueKind == JsonValueKind.Array)
                    return new HashSet<string>(arr.EnumerateArray().Select(e => e.GetString()!), StringComparer.Ordinal);
            }
            catch { /* ignore */ }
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
            catch { /* ignore */ }
            return new HashSet<string>();
        }
    }
}
