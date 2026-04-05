using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Config;

// ═══════════════════════════════════════════════════════════════════════════════
//  PlaygroundMode — spins up a pre-configured in-memory node with demo topics,
//  sample data, and optional auto-shutdown for quick experimentation.
// ═══════════════════════════════════════════════════════════════════════════════

public sealed class PlaygroundMode : IAsyncDisposable
{
    private IBeepStreamNode _node;
    private IBrokerAdapter _broker;
    private CancellationTokenSource _shutdownCts;
    private Task _autoShutdownTask;
    private bool _disposed;

    public IBeepStreamNode Node => _node;
    public IReadOnlyList<string> DemoTopics { get; private set; } = Array.Empty<string>();

    /// <summary>
    /// Start a playground session with in-memory defaults, demo topics, and sample data.
    /// If <paramref name="autoShutdownAfter"/> is set, the node shuts down after that duration.
    /// </summary>
    public async Task StartAsync(PlaygroundOptions options = null, CancellationToken ct = default)
    {
        options ??= new PlaygroundOptions();

        _node   = BeepStreaming.CreateInMemory(options.InstanceId ?? "playground");
        _broker = GetBrokerFromNode(_node);

        await _node.StartAsync(ct).ConfigureAwait(false);

        // Create demo topics
        var topics = options.DemoTopics ?? new[] { "demo.orders", "demo.events", "demo.logs" };
        foreach (var topic in topics)
            await _broker.EnsureTopicAsync(new TopicDescriptor { TopicName = topic }, ct).ConfigureAwait(false);
        DemoTopics = topics.ToList();

        // Seed sample data
        if (options.SeedSampleData)
            await SeedSampleDataAsync(topics, options.SampleMessageCount, ct).ConfigureAwait(false);

        // Auto-shutdown timer
        if (options.AutoShutdownAfter.HasValue)
        {
            _shutdownCts = new CancellationTokenSource();
            _autoShutdownTask = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(options.AutoShutdownAfter.Value, _shutdownCts.Token).ConfigureAwait(false);
                    await DisposeAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
            });
        }
    }

    private async Task SeedSampleDataAsync(IEnumerable<string> topics, int countPerTopic, CancellationToken ct)
    {
        foreach (var topic in topics)
        {
            for (int i = 0; i < countPerTopic; i++)
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    id = i,
                    timestamp = DateTime.UtcNow.AddSeconds(-countPerTopic + i),
                    message = $"Sample message {i} for {topic}"
                });

                await _broker.PublishAsync(new BrokerPublishRequest
                {
                    Topic        = topic,
                    EventId      = $"seed-{topic}-{i}",
                    PayloadBytes = payload,
                    ContentType  = "application/json"
                }, ct).ConfigureAwait(false);
            }
        }
    }

    private static IBrokerAdapter GetBrokerFromNode(IBeepStreamNode node)
    {
        // BeepStreamingNode exposes the broker through its coordinator
        if (node is BeepStreamingNode bsn)
        {
            var coordinator = bsn.GetType().GetProperty("Coordinator",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?
                .GetValue(bsn);
            var brokerProp = coordinator?.GetType().GetProperty("Broker");
            if (brokerProp?.GetValue(coordinator) is IBrokerAdapter adapter)
                return adapter;
        }
        // Fallback: create a fresh in-memory broker (won't share state with node)
        return new InMemoryBrokerAdapter();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _shutdownCts?.Cancel();
        if (_autoShutdownTask != null)
            try { await _autoShutdownTask.ConfigureAwait(false); } catch { }
        _shutdownCts?.Dispose();
        if (_node != null) await _node.DisposeAsync().ConfigureAwait(false);
    }
}

public sealed class PlaygroundOptions
{
    public string InstanceId { get; set; }
    public string[] DemoTopics { get; set; }
    public bool SeedSampleData { get; set; } = true;
    public int SampleMessageCount { get; set; } = 10;
    public TimeSpan? AutoShutdownAfter { get; set; }
}

// ═══════════════════════════════════════════════════════════════════════════════
//  ConfigValidator — validates streaming configuration files / objects and
//  returns structured diagnostics with suggested fixes.
// ═══════════════════════════════════════════════════════════════════════════════

public sealed class ConfigValidator
{
    private readonly List<IConfigRule> _rules = new();

    public ConfigValidator()
    {
        // Built-in rules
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

        // Try parse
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

            // Check for unknown properties (warn)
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

            // Tiered storage validation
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

public enum ConfigSeverity { Info, Warning, Error }

public sealed record ConfigDiagnostic(ConfigSeverity Severity, string Field, string Message, string SuggestedFix);

public sealed record ConfigValidationResult(bool IsValid, IReadOnlyList<ConfigDiagnostic> Diagnostics);

// ── Validation rule contracts ─────────────────────────────────────────────────

public interface IConfigRule
{
    ConfigDiagnostic Evaluate(object target);
}

public sealed class RequiredFieldRule : IConfigRule
{
    private readonly string _field;
    private readonly Func<object, string> _extractor;

    public RequiredFieldRule(string field, Func<object, string> extractor) { _field = field; _extractor = extractor; }

    public ConfigDiagnostic Evaluate(object target)
    {
        var value = _extractor(target);
        return string.IsNullOrWhiteSpace(value)
            ? new ConfigDiagnostic(ConfigSeverity.Warning, _field, $"'{_field}' is not set; a random value will be generated.", $"Set '{_field}' explicitly.")
            : null;
    }
}

public sealed class RangeRule : IConfigRule
{
    private readonly string _field;
    private readonly Func<object, double?> _extractor;
    private readonly double _min, _max;

    public RangeRule(string field, Func<object, double?> extractor, double min, double max)
    { _field = field; _extractor = extractor; _min = min; _max = max; }

    public ConfigDiagnostic Evaluate(object target)
    {
        var value = _extractor(target);
        if (value == null) return null; // optional
        return value < _min || value > _max
            ? new ConfigDiagnostic(ConfigSeverity.Error, _field, $"'{_field}' value {value} is out of range [{_min}..{_max}].", $"Set '{_field}' between {_min} and {_max}.")
            : null;
    }
}
