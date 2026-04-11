using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>Severity level of a configuration diagnostic.</summary>
public enum ConfigSeverity { Info, Warning, Error }

/// <summary>A single diagnostic produced by <see cref="ConfigValidator"/>.</summary>
public sealed record ConfigDiagnostic(ConfigSeverity Severity, string Field, string Message, string SuggestedFix);

/// <summary>Aggregated result of a configuration validation run.</summary>
public sealed record ConfigValidationResult(bool IsValid, IReadOnlyList<ConfigDiagnostic> Diagnostics);

/// <summary>
/// Contract for a single named validation rule.
/// Implement to add custom rules to <see cref="ConfigValidator.AddRule"/>.
/// </summary>
public interface IConfigRule
{
    ConfigDiagnostic Evaluate(object target);
}

/// <summary>
/// Validates streaming configuration files and <see cref="BeepStreamingOptions"/> objects,
/// returning structured diagnostics with suggested fixes.
/// </summary>
public sealed class ConfigValidator
{
    private readonly List<IConfigRule> _rules = new();

    public ConfigValidator()
    {
        _rules.Add(new RequiredFieldRule("InstanceId", o => GetProp(o, "InstanceId")));
        _rules.Add(new RangeRule("TierWarmAgeThresholdMs", o => GetNumericProp(o, "TierWarmAgeThresholdMs"), 0, long.MaxValue));
    }

    /// <summary>Add a custom validation rule.</summary>
    public ConfigValidator AddRule(IConfigRule rule) { _rules.Add(rule); return this; }

    /// <summary>Validate a <see cref="BeepStreamingOptions"/> object.</summary>
    public ConfigValidationResult Validate(BeepStreamingOptions options) =>
        RunRules(options);

    /// <summary>Validate a JSON config file on disk.</summary>
    public async Task<ConfigValidationResult> ValidateFileAsync(string filePath, CancellationToken ct = default)
    {
        if (!File.Exists(filePath))
            return new ConfigValidationResult(false, new[] { new ConfigDiagnostic(ConfigSeverity.Error, "File", $"File not found: {filePath}", null) });

        string json;
        try
        {
            json = await File.ReadAllTextAsync(filePath, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return new ConfigValidationResult(false, new[] { new ConfigDiagnostic(ConfigSeverity.Error, "File", $"Cannot read file: {ex.Message}", null) });
        }

        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException jex)
        {
            return new ConfigValidationResult(false, new[] { new ConfigDiagnostic(ConfigSeverity.Error, "JSON", $"Invalid JSON: {jex.Message}", "Fix JSON syntax.") });
        }

        using (doc)
        {
            var diags = new List<ConfigDiagnostic>();
            var root  = doc.RootElement;

            var knownKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "InstanceId", "StorageProviderName", "IdempotencyProviderName",
                "DeadLetterProviderName", "OutboxProviderName", "CheckpointProviderName",
                "LeaderElectionProviderName", "EventStoreProviderName", "PayloadStoreProviderName",
                "SagaStoreProviderName", "OffsetSeekerProviderName", "SchemaRegistryProviderName",
                "DistributedLockProviderName", "DlqReprocessorProviderName", "ConsumerLagMonitorProviderName",
                "TenantRegistryProviderName", "SnapshotStoreProviderName",
                "TieredStorageEnabled", "TierObjectStoreProviderName", "TierObjectStoreBasePath",
                "TierWarmAgeThresholdMs", "TierColdAgeThresholdMs"
            };

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in root.EnumerateObject())
                {
                    if (!knownKeys.Contains(prop.Name))
                        diags.Add(new ConfigDiagnostic(ConfigSeverity.Warning, prop.Name, $"Unknown config key '{prop.Name}'.", "Check spelling or remove."));
                }
            }

            if (root.TryGetProperty("TieredStorageEnabled", out var tiered) && tiered.GetBoolean())
            {
                if (!root.TryGetProperty("TierObjectStoreBasePath", out _))
                    diags.Add(new ConfigDiagnostic(ConfigSeverity.Error, "TierObjectStoreBasePath",
                        "TieredStorageEnabled=true but TierObjectStoreBasePath is missing.", "Set TierObjectStoreBasePath."));
            }

            return new ConfigValidationResult(diags.All(d => d.Severity != ConfigSeverity.Error), diags);
        }
    }

    private ConfigValidationResult RunRules(object target)
    {
        var diags = new List<ConfigDiagnostic>();
        foreach (var rule in _rules)
        {
            var d = rule.Evaluate(target);
            if (d != null) diags.Add(d);
        }
        return new ConfigValidationResult(diags.All(d => d.Severity != ConfigSeverity.Error), diags);
    }

    private static string GetProp(object obj, string name) =>
        obj?.GetType().GetProperty(name)?.GetValue(obj)?.ToString();

    private static double? GetNumericProp(object obj, string name)
    {
        var val = obj?.GetType().GetProperty(name)?.GetValue(obj);
        if (val == null) return null;
        return Convert.ToDouble(val);
    }
}
