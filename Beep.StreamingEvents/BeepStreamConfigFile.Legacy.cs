using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed record BeepStreamConfigLoadReport(BeepStreamConfigFile Config, IReadOnlyList<string> Warnings);

    public sealed partial class BeepStreamConfigFile
    {
        public static BeepStreamConfigLoadReport ParseJsonWithDiagnostics(string text, string? sourcePath = null)
        {
            if (string.IsNullOrWhiteSpace(text))
                return new BeepStreamConfigLoadReport(new BeepStreamConfigFile(), Array.Empty<string>());

            var jsonOptions = new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            };

            using var doc = JsonDocument.Parse(text, jsonOptions);
            var warnings = AnalyzeJsonWarningsFromDoc(doc, sourcePath, text);
            var config   = ParseJsonFromDoc(doc);
            return new BeepStreamConfigLoadReport(config, warnings);
        }

        public static BeepStreamConfigLoadReport LoadJsonWithDiagnostics(string filePath)
        {
            var (fullPath, text) = ReadConfigText(filePath, nameof(filePath));
            return ParseJsonWithDiagnostics(text, fullPath);
        }

        public static async Task<BeepStreamConfigLoadReport> LoadJsonWithDiagnosticsAsync(
            string filePath,
            CancellationToken ct = default)
        {
            var (fullPath, text) = await ReadConfigTextAsync(filePath, nameof(filePath), ct).ConfigureAwait(false);
            return ParseJsonWithDiagnostics(text, fullPath);
        }

        internal static IReadOnlyList<string> AnalyzeJsonWarningsFromDoc(
            JsonDocument doc, string? sourcePath, string? text = null)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return Array.Empty<string>();

            return AnalyzeWarningsFromRoot(doc.RootElement, sourcePath);
        }

        private static IReadOnlyList<string> AnalyzeJsonWarnings(string text, string? sourcePath)
        {
            if (string.IsNullOrWhiteSpace(text))
                return Array.Empty<string>();

            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });

            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return Array.Empty<string>();

            return AnalyzeWarningsFromRoot(doc.RootElement, sourcePath);
        }

        private static IReadOnlyList<string> AnalyzeWarningsFromRoot(JsonElement root, string? sourcePath)
        {
            var warnings = new List<string>();
            var sourceLabel = string.IsNullOrWhiteSpace(sourcePath)
                ? "the loaded node-config file"
                : sourcePath;

            if (!TryGetProperty(root, "configVersion", out _))
            {
                warnings.Add($"{sourceLabel} has no 'configVersion' marker. It is treated as a pre-versioned node-config file; re-save the file to persist the canonical version marker.");
            }
            else if (!TryReadConfigVersion(root, out var configVersion))
            {
                warnings.Add($"{sourceLabel} has an unreadable 'configVersion' value. Re-save the file to persist a supported canonical version marker.");
            }
            else if (configVersion > CurrentJsonConfigVersion)
            {
                warnings.Add($"{sourceLabel} targets configVersion {configVersion}, which is newer than the current writer version {CurrentJsonConfigVersion}. Unknown fields may still load, but re-save only after verifying compatibility.");
            }

            if (TryGetProperty(root, "properties", out var propertiesElement)
                && propertiesElement.ValueKind == JsonValueKind.Object)
            {
                var legacyAliases = propertiesElement.EnumerateObject()
                    .Select(property => (RawKey: property.Name, NormalizedKey: NormalizeKey(property.Name)))
                    .Where(item => !string.Equals(item.RawKey, item.NormalizedKey, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(item => item.RawKey, StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (legacyAliases.Length > 0)
                {
                    var sample = string.Join(", ",
                        legacyAliases
                            .Take(3)
                            .Select(item => $"'{item.RawKey}' -> '{item.NormalizedKey}'"));
                    var remainder = legacyAliases.Length > 3
                        ? $" and {legacyAliases.Length - 3} more"
                        : string.Empty;
                    warnings.Add($"{sourceLabel} still uses legacy property aliases inside the properties bag: {sample}{remainder}. Re-save the file to persist canonical keys.");
                }
            }

            if (TryGetProperty(root, "storage", out var storageElement)
                && storageElement.ValueKind == JsonValueKind.Object
                && TryGetProperty(storageElement, "file", out var fileStorageElement)
                && fileStorageElement.ValueKind == JsonValueKind.Object
                && !TryGetProperty(fileStorageElement, "dataDir", out _)
                && TryGetProperty(fileStorageElement, "connectionString", out _))
            {
                warnings.Add($"{sourceLabel} uses the legacy file-provider field 'storage.file.connectionString'. It is migrated to 'storage.file.data.dir' at load time; re-save the file to persist the canonical field.");
            }

            return warnings;
        }
    }
}