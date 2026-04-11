using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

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
        private readonly ILogger<FileSchemaRegistry>? _logger;
        private int _nextId;

        public FileSchemaRegistry(BeepStreamConfigFile config, ILogger<FileSchemaRegistry>? logger = null)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _schemasDir = Path.Combine(dataDir, "schemas");
            _compatDir  = Path.Combine(dataDir, "schema_compat");
            _logger = logger;
            Directory.CreateDirectory(_schemasDir);
            Directory.CreateDirectory(_compatDir);
            _nextId = ScanMaxId() + 1;
        }

        public FileSchemaRegistry(string dataDir, ILogger<FileSchemaRegistry>? logger = null)
        {
            _schemasDir = Path.Combine(dataDir, "schemas");
            _compatDir  = Path.Combine(dataDir, "schema_compat");
            _logger = logger;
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
                var doc = await TryReadDocAsync<SchemaDoc>(file, "schema registration idempotency scan", cancellationToken).ConfigureAwait(false);
                if (doc is not null
                    && doc.SchemaDefinition == schemaDefinition
                    && doc.Format == (int)format
                    && TryToEntry(doc, file, "schema registration idempotency scan", out var existingEntry))
                {
                    return existingEntry;
                }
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
            return new SchemaEntry
            {
                SchemaId = entry.SchemaId,
                Subject = entry.Subject,
                Version = entry.Version,
                Format = (StreamSchemaFormat)entry.Format,
                SchemaDefinition = entry.SchemaDefinition,
                RegisteredAt = DateTimeOffset.Parse(entry.RegisteredAt)
            };
        }

        public async Task<SchemaEntry?> GetSchemaByIdAsync(int schemaId, CancellationToken cancellationToken = default)
        {
            foreach (var subDir in SafeGetDirectories(_schemasDir))
            {
                foreach (var file in Directory.GetFiles(subDir, "*.json"))
                {
                    var doc = await TryReadDocAsync<SchemaDoc>(file, "schema ID lookup", cancellationToken).ConfigureAwait(false);
                    if (doc?.SchemaId == schemaId
                        && TryToEntry(doc, file, "schema ID lookup", out var entry))
                    {
                        return entry;
                    }
                }
            }
            return null;
        }

        public async Task<SchemaEntry?> GetLatestSchemaAsync(string subject, CancellationToken cancellationToken = default)
        {
            var subjectDir = SubjectDir(subject);
            if (!Directory.Exists(subjectDir)) return null;

            var files = Directory.GetFiles(subjectDir, "*.json").OrderByDescending(f => f).ToArray();
            foreach (var file in files)
            {
                var doc = await TryReadDocAsync<SchemaDoc>(file, "latest schema lookup", cancellationToken).ConfigureAwait(false);
                if (doc is not null && TryToEntry(doc, file, "latest schema lookup", out var entry))
                    return entry;
            }

            return null;
        }

        public async Task<SchemaEntry?> GetSchemaByVersionAsync(
            string subject, int version, CancellationToken cancellationToken = default)
        {
            var path = Path.Combine(SubjectDir(subject), $"{version:D6}.json");
            if (!File.Exists(path)) return null;
            var doc = await TryReadDocAsync<SchemaDoc>(path, "schema version lookup", cancellationToken).ConfigureAwait(false);
            return doc is not null && TryToEntry(doc, path, "schema version lookup", out var entry)
                ? entry
                : null;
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

            var allDocs = new List<(SchemaDoc Doc, string Path)>();
            foreach (var file in Directory.GetFiles(subjectDir, "*.json").OrderBy(f => f))
            {
                var doc = await TryReadDocAsync<SchemaDoc>(file, "schema compatibility scan", cancellationToken).ConfigureAwait(false);
                if (doc is not null) allDocs.Add((doc, file));
            }

            if (allDocs.Count == 0)
                return SchemaValidationResult.Compatible(mode);

            var toCheck = mode is SchemaRegistryCompatibilityMode.BackwardTransitive
                                 or SchemaRegistryCompatibilityMode.ForwardTransitive
                                 or SchemaRegistryCompatibilityMode.FullTransitive
                ? allDocs
                : new List<(SchemaDoc Doc, string Path)> { allDocs[^1] };

            var violations = new List<string>();
            var needsNewProperties = mode is SchemaRegistryCompatibilityMode.Backward
                                           or SchemaRegistryCompatibilityMode.Full
                                           or SchemaRegistryCompatibilityMode.BackwardTransitive
                                           or SchemaRegistryCompatibilityMode.FullTransitive;
            var needsNewRequired = mode is SchemaRegistryCompatibilityMode.Forward
                                         or SchemaRegistryCompatibilityMode.Full
                                         or SchemaRegistryCompatibilityMode.ForwardTransitive
                                         or SchemaRegistryCompatibilityMode.FullTransitive;
            var newRequired = new HashSet<string>(StringComparer.Ordinal);
            var newProperties = new HashSet<string>(StringComparer.Ordinal);

            if ((needsNewProperties || needsNewRequired)
                && !TryExtractSchemaInfo(schemaDefinition, subject, null, "candidate", out newRequired, out newProperties))
            {
                violations.Add($"Candidate schema for subject '{subject}' is not valid JSON.");
                return SchemaValidationResult.Incompatible(mode, violations.AsReadOnly());
            }

            foreach (var (entry, path) in toCheck)
            {
                if ((StreamSchemaFormat)entry.Format != StreamSchemaFormat.Json)
                    continue;

                if (mode is SchemaRegistryCompatibilityMode.Backward
                           or SchemaRegistryCompatibilityMode.Full
                           or SchemaRegistryCompatibilityMode.BackwardTransitive
                           or SchemaRegistryCompatibilityMode.FullTransitive)
                {
                    if (!TryExtractSchemaInfo(entry.SchemaDefinition, entry.Subject, entry.Version, "stored", out var existingRequired, out _))
                    {
                        violations.Add($"Cannot evaluate compatibility against corrupt schema v{entry.Version} for subject '{entry.Subject}'.");
                        continue;
                    }

                    var newProps = newProperties;
                    foreach (var req in existingRequired)
                        if (!newProps.Contains(req))
                            violations.Add($"Backward-compat violation (v{entry.Version}): required field '{req}' was removed.");
                }

                if (mode is SchemaRegistryCompatibilityMode.Forward
                           or SchemaRegistryCompatibilityMode.Full
                           or SchemaRegistryCompatibilityMode.ForwardTransitive
                           or SchemaRegistryCompatibilityMode.FullTransitive)
                {
                    if (!TryExtractSchemaInfo(entry.SchemaDefinition, entry.Subject, entry.Version, "stored", out _, out var existingProps))
                    {
                        violations.Add($"Cannot evaluate compatibility against corrupt schema v{entry.Version} for subject '{entry.Subject}'.");
                        continue;
                    }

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
                        var doc = FileJsonDocumentStore.Read<SchemaDoc>(file);
                        if (doc is null)
                        {
                            _logger?.LogWarning(
                                "File schema registry skipped empty or unreadable schema document {FilePath} during startup scan.",
                                file);
                            continue;
                        }

                        if (doc.SchemaId > max) max = doc.SchemaId;
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex,
                            "File schema registry skipped corrupt schema document {FilePath} during startup scan.",
                            file);
                    }
                }
            }
            return max;
        }

        private static string[] SafeGetDirectories(string path) =>
            Directory.Exists(path) ? Directory.GetDirectories(path) : Array.Empty<string>();

        private bool TryToEntry(SchemaDoc doc, string path, string context, out SchemaEntry entry)
        {
            if (!DateTimeOffset.TryParse(doc.RegisteredAt, out var registeredAt))
            {
                _logger?.LogWarning(
                    "File schema registry skipped schema document {FilePath} during {Context} because RegisteredAt was invalid.",
                    path,
                    context);
                entry = default!;
                return false;
            }

            entry = new SchemaEntry
            {
                SchemaId = doc.SchemaId,
                Subject = doc.Subject,
                Version = doc.Version,
                Format = (StreamSchemaFormat)doc.Format,
                SchemaDefinition = doc.SchemaDefinition,
                RegisteredAt = registeredAt
            };
            return true;
        }

        private async Task<T?> TryReadDocAsync<T>(string path, string context, CancellationToken ct) where T : class
        {
            try
            {
                var doc = await FileJsonDocumentStore.ReadAsync<T>(path, cancellationToken: ct).ConfigureAwait(false);
                if (doc is null)
                {
                    _logger?.LogWarning(
                        "File schema registry skipped empty or unreadable schema document {FilePath} during {Context}.",
                        path,
                        context);
                }

                return doc;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "File schema registry skipped corrupt schema document {FilePath} during {Context}.",
                    path,
                    context);
                return null;
            }
        }

        private static async Task WriteDocAsync<T>(string path, T doc, CancellationToken ct)
            => await FileJsonDocumentStore.WriteAtomicAsync(path, doc, cancellationToken: ct).ConfigureAwait(false);

        private bool TryExtractSchemaInfo(
            string schemaJson,
            string subject,
            int? version,
            string source,
            out HashSet<string> requiredFields,
            out HashSet<string> properties)
        {
            requiredFields = new HashSet<string>(StringComparer.Ordinal);
            properties = new HashSet<string>(StringComparer.Ordinal);

            try
            {
                using var doc = JsonDocument.Parse(schemaJson);
                if (doc.RootElement.TryGetProperty("required", out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    requiredFields = new HashSet<string>(
                        arr.EnumerateArray()
                            .Select(e => e.GetString())
                            .Where(v => !string.IsNullOrEmpty(v))
                            .Cast<string>(),
                        StringComparer.Ordinal);
                }

                if (doc.RootElement.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object)
                    properties = new HashSet<string>(props.EnumerateObject().Select(p => p.Name), StringComparer.Ordinal);

                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "File schema registry found invalid {Source} schema JSON for subject {Subject} version {Version}; compatibility checks will reject it.",
                    source,
                    subject,
                    version?.ToString() ?? "candidate");
                return false;
            }
        }
    }
}
