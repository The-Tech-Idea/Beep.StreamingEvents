using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Fully in-memory <see cref="ISchemaRegistry"/> implementation for local development and unit tests.
    /// <para>
    /// Features:
    /// <list type="bullet">
    ///   <item>Auto-incrementing numeric schema IDs (aligned with Confluent wire format)</item>
    ///   <item>Per-subject version history</item>
    ///   <item>Backward compatibility checking for JSON schemas (required fields must not be removed)</item>
    ///   <item>Per-subject configurable compatibility mode</item>
    ///   <item>Idempotent registration — identical schemas re-use the same ID</item>
    /// </list>
    /// </para>
    /// Thread-safe. No broker SDK dependency.
    /// </summary>
    public sealed class InMemoryStreamSchemaRegistry : ISchemaRegistry
    {
        // Subject → ordered list of schema versions (index 0 = version 1)
        private readonly ConcurrentDictionary<string, List<SchemaEntry>> _subjects =
            new(StringComparer.OrdinalIgnoreCase);

        // Global schema ID → entry (for fast by-ID lookup)
        private readonly ConcurrentDictionary<int, SchemaEntry> _byId = new();

        // Per-subject compatibility mode
        private readonly ConcurrentDictionary<string, SchemaRegistryCompatibilityMode> _compatibility =
            new(StringComparer.OrdinalIgnoreCase);

        // Global ID counter
        private int _nextId = 1;

        // ── ISchemaRegistry ───────────────────────────────────────────────────

        /// <inheritdoc/>
        public Task<SchemaEntry> RegisterSchemaAsync(
            string subject,
            string schemaDefinition,
            StreamSchemaFormat format,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(subject);
            ArgumentNullException.ThrowIfNull(schemaDefinition);

            var versions = _subjects.GetOrAdd(subject, _ => new List<SchemaEntry>());

            lock (versions)
            {
                // Idempotent: if the exact definition already exists return existing entry
                var existing = versions.FirstOrDefault(e =>
                    e.SchemaDefinition == schemaDefinition && e.Format == format);

                if (existing is not null)
                    return Task.FromResult(existing);

                var newId      = Interlocked.Increment(ref _nextId) - 1;
                var newVersion = versions.Count + 1;

                var entry = new SchemaEntry
                {
                    SchemaId         = newId,
                    Subject          = subject,
                    Version          = newVersion,
                    Format           = format,
                    SchemaDefinition = schemaDefinition,
                    RegisteredAt     = DateTimeOffset.UtcNow
                };

                versions.Add(entry);
                _byId[newId] = entry;

                return Task.FromResult(entry);
            }
        }

        /// <inheritdoc/>
        public Task<SchemaEntry?> GetSchemaByIdAsync(int schemaId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_byId.TryGetValue(schemaId, out var e) ? e : (SchemaEntry?)null);

        /// <inheritdoc/>
        public Task<SchemaEntry?> GetLatestSchemaAsync(string subject, CancellationToken cancellationToken = default)
        {
            if (!_subjects.TryGetValue(subject, out var versions))
                return Task.FromResult((SchemaEntry?)null);

            lock (versions)
            {
                return Task.FromResult(versions.Count == 0 ? null : versions[^1]);
            }
        }

        /// <inheritdoc/>
        public Task<SchemaEntry?> GetSchemaByVersionAsync(
            string subject, int version, CancellationToken cancellationToken = default)
        {
            if (!_subjects.TryGetValue(subject, out var versions))
                return Task.FromResult((SchemaEntry?)null);

            lock (versions)
            {
                var entry = versions.FirstOrDefault(e => e.Version == version);
                return Task.FromResult(entry);
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<int>> ListVersionsAsync(string subject, CancellationToken cancellationToken = default)
        {
            if (!_subjects.TryGetValue(subject, out var versions))
                return Task.FromResult<IReadOnlyList<int>>(Array.Empty<int>());

            lock (versions)
            {
                IReadOnlyList<int> result = versions.Select(e => e.Version).ToList().AsReadOnly();
                return Task.FromResult(result);
            }
        }

        /// <inheritdoc/>
        public Task<SchemaValidationResult> CheckCompatibilityAsync(
            string subject,
            string schemaDefinition,
            SchemaRegistryCompatibilityMode mode,
            CancellationToken cancellationToken = default)
        {
            if (!_subjects.TryGetValue(subject, out var versions))
            {
                // No history — any schema is compatible with an empty subject
                return Task.FromResult(SchemaValidationResult.Compatible(mode));
            }

            List<SchemaEntry> snapshot;
            lock (versions) { snapshot = versions.ToList(); }

            if (snapshot.Count == 0)
                return Task.FromResult(SchemaValidationResult.Compatible(mode));

            // For transitive modes we check against ALL versions; otherwise only the latest
            var toCheck = mode is SchemaRegistryCompatibilityMode.BackwardTransitive
                                 or SchemaRegistryCompatibilityMode.ForwardTransitive
                                 or SchemaRegistryCompatibilityMode.FullTransitive
                ? snapshot
                : new List<SchemaEntry> { snapshot[^1] };

            var violations = new List<string>();

            foreach (var existing in toCheck)
            {
                if (existing.Format != StreamSchemaFormat.Json)
                    continue; // Only JSON Schema backward-compat checking is implemented here

                // Backward: new schema readers must still be able to read data written with existing.
                // Rule: all required fields in existing schema must still be present in new schema.
                if (mode is SchemaRegistryCompatibilityMode.Backward
                           or SchemaRegistryCompatibilityMode.Full
                           or SchemaRegistryCompatibilityMode.BackwardTransitive
                           or SchemaRegistryCompatibilityMode.FullTransitive)
                {
                    var existingRequired = ExtractRequiredFields(existing.SchemaDefinition);
                    var newProps          = ExtractProperties(schemaDefinition);

                    foreach (var req in existingRequired)
                    {
                        if (!newProps.Contains(req))
                            violations.Add($"Backward-compat violation (v{existing.Version}): required field '{req}' was removed.");
                    }
                }

                // Forward: existing schema readers must still be able to read data written with new schema.
                // Rule: all required fields in new schema must also exist in existing schema.
                if (mode is SchemaRegistryCompatibilityMode.Forward
                           or SchemaRegistryCompatibilityMode.Full
                           or SchemaRegistryCompatibilityMode.ForwardTransitive
                           or SchemaRegistryCompatibilityMode.FullTransitive)
                {
                    var newRequired   = ExtractRequiredFields(schemaDefinition);
                    var existingProps = ExtractProperties(existing.SchemaDefinition);

                    foreach (var req in newRequired)
                    {
                        if (!existingProps.Contains(req))
                            violations.Add($"Forward-compat violation (v{existing.Version}): new required field '{req}' is absent in existing schema.");
                    }
                }
            }

            var result = violations.Count == 0
                ? SchemaValidationResult.Compatible(mode)
                : SchemaValidationResult.Incompatible(mode, violations.AsReadOnly());

            return Task.FromResult(result);
        }

        /// <inheritdoc/>
        public Task DeleteSchemaAsync(string subject, int version, CancellationToken cancellationToken = default)
        {
            if (!_subjects.TryGetValue(subject, out var versions))
                return Task.CompletedTask;

            lock (versions)
            {
                var entry = versions.FirstOrDefault(e => e.Version == version);
                if (entry is not null)
                {
                    versions.Remove(entry);
                    _byId.TryRemove(entry.SchemaId, out _);
                }
            }
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task SetCompatibilityModeAsync(
            string subject,
            SchemaRegistryCompatibilityMode mode,
            CancellationToken cancellationToken = default)
        {
            _compatibility[subject] = mode;
            return Task.CompletedTask;
        }

        // ── Test helper ───────────────────────────────────────────────────────

        /// <summary>Removes all subjects and resets ID counter. Call between unit tests.</summary>
        public void Reset()
        {
            _subjects.Clear();
            _byId.Clear();
            _compatibility.Clear();
            _nextId = 1;
        }

        // ── Internal helpers ──────────────────────────────────────────────────

        /// <summary>
        /// Extracts the "required" array from a JSON Schema object (<c>{"required":["a","b"],...}</c>).
        /// Returns empty set on parse failure.
        /// </summary>
        private static HashSet<string> ExtractRequiredFields(string schemaJson)
        {
            try
            {
                using var doc = JsonDocument.Parse(schemaJson);
                if (!doc.RootElement.TryGetProperty("required", out var req) ||
                    req.ValueKind != JsonValueKind.Array)
                    return new HashSet<string>(StringComparer.Ordinal);

                var result = new HashSet<string>(StringComparer.Ordinal);
                foreach (var el in req.EnumerateArray())
                    if (el.ValueKind == JsonValueKind.String)
                        result.Add(el.GetString()!);

                return result;
            }
            catch
            {
                return new HashSet<string>(StringComparer.Ordinal);
            }
        }

        /// <summary>
        /// Extracts the top-level "properties" key names from a JSON Schema object.
        /// Returns empty set on parse failure.
        /// </summary>
        private static HashSet<string> ExtractProperties(string schemaJson)
        {
            try
            {
                using var doc = JsonDocument.Parse(schemaJson);
                if (!doc.RootElement.TryGetProperty("properties", out var props) ||
                    props.ValueKind != JsonValueKind.Object)
                    return new HashSet<string>(StringComparer.Ordinal);

                var result = new HashSet<string>(StringComparer.Ordinal);
                foreach (var prop in props.EnumerateObject())
                    result.Add(prop.Name);

                return result;
            }
            catch
            {
                return new HashSet<string>(StringComparer.Ordinal);
            }
        }
    }
}
