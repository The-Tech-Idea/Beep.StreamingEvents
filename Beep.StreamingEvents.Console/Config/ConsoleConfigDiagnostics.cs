using Microsoft.Extensions.Configuration;
using System.Runtime.CompilerServices;

namespace TheTechIdea.Beep.StreamandEvents.Console;

internal enum ConfigSourceState
{
    Active,
    Shadowed,
    Missing,
    NoOverrides,
}

internal sealed record ConfigKeySource(string Label, string MatchedKey);

internal sealed record ConfigSourceLayer(string Label, ConfigSourceState State, IReadOnlyList<string> WinningKeys);

internal sealed record ConfigDiagnosticsReport(
    IReadOnlyDictionary<string, ConfigKeySource> KeySources,
    IReadOnlyList<ConfigSourceLayer> Layers,
    IReadOnlyList<string> Warnings)
{
    public IReadOnlyDictionary<string, string> ToDisplayMap()
        => KeySources.ToDictionary(kv => kv.Key, kv => kv.Value.Label, StringComparer.OrdinalIgnoreCase);
}

internal static class ConsoleConfigDiagnostics
{
    public static ConfigDiagnosticsReport Describe(IConfiguration configuration, IReadOnlyDictionary<string, string> config)
    {
        if (configuration is not IConfigurationRoot root || config.Count == 0)
            return new ConfigDiagnosticsReport(
                new Dictionary<string, ConfigKeySource>(StringComparer.OrdinalIgnoreCase),
                Array.Empty<ConfigSourceLayer>(),
                Array.Empty<string>());

        var providers = root.Providers.ToList();
        var descriptors = providers.ToDictionary(
            provider => provider,
            DescribeProvider,
            ReferenceEqualityComparer<IConfigurationProvider>.Instance);

        var keySources = new Dictionary<string, ConfigKeySource>(StringComparer.OrdinalIgnoreCase);
        var winningKeysByProvider = new Dictionary<IConfigurationProvider, HashSet<string>>(
            ReferenceEqualityComparer<IConfigurationProvider>.Instance);

        foreach (var kv in config.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)))
        {
            var resolved = ResolveSource(kv.Key, providers, descriptors);
            if (resolved is null)
                continue;

            keySources[kv.Key] = new ConfigKeySource(resolved.Descriptor.Label, resolved.MatchedKey);

            if (!winningKeysByProvider.TryGetValue(resolved.Provider, out var keys))
            {
                keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                winningKeysByProvider[resolved.Provider] = keys;
            }

            keys.Add(kv.Key);
        }

        var defaultPaths = new HashSet<string>(
            BeepStreamConfigFile.GetDefaultNodeConfigSearchPaths()
                .Select(Path.GetFullPath),
            StringComparer.OrdinalIgnoreCase);

        var layers = new List<ConfigSourceLayer>();
        for (var index = providers.Count - 1; index >= 0; index--)
        {
            var provider = providers[index];
            var descriptor = descriptors[provider];
            var winningKeys = winningKeysByProvider.TryGetValue(provider, out var keys)
                ? keys.OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToArray()
                : Array.Empty<string>();

            var include = winningKeys.Length > 0
                          || descriptor.IsCommandLine
                          || descriptor.IsBeepEnvironment
                          || descriptor.IsDefaultNodeConfig(defaultPaths);
            if (!include)
                continue;

            layers.Add(new ConfigSourceLayer(
                descriptor.Label,
                DetermineState(descriptor, winningKeys.Length),
                winningKeys));
        }

        var warnings = DescribeWarnings(defaultPaths);
        return new ConfigDiagnosticsReport(keySources, layers, warnings);
    }

    private static IReadOnlyList<string> DescribeWarnings(ISet<string> defaultPaths)
    {
        var warnings = new List<string>();
        var existingPaths = BeepStreamConfigFile.GetDefaultNodeConfigSearchPaths()
            .Select(Path.GetFullPath)
            .Where(File.Exists)
            .ToArray();

        if (existingPaths.Length > 1)
        {
            warnings.Add($"Multiple default node-config files are present. Startup merges them in order and later files win: {string.Join(" -> ", existingPaths)}.");
        }

        foreach (var path in existingPaths.Where(defaultPaths.Contains))
        {
            var report = BeepStreamConfigFile.LoadJsonWithDiagnostics(path);
            warnings.AddRange(report.Warnings);
        }

        return warnings;
    }

    private static ResolvedSource? ResolveSource(
        string key,
        IReadOnlyList<IConfigurationProvider> providers,
        IReadOnlyDictionary<IConfigurationProvider, ProviderDescriptor> descriptors)
    {
        var candidateKeys = GetLookupKeys(key);
        for (var index = providers.Count - 1; index >= 0; index--)
        {
            var provider = providers[index];
            foreach (var candidateKey in candidateKeys)
            {
                if (provider.TryGet(candidateKey, out var value) && !string.IsNullOrWhiteSpace(value))
                    return new ResolvedSource(provider, descriptors[provider], candidateKey);
            }
        }

        return null;
    }

    private static IReadOnlyList<string> GetLookupKeys(string key)
    {
        var normalizedKey = BeepStreamConfigFile.NormalizeKey(key);
        var candidateKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            normalizedKey,
            $"properties:{normalizedKey}",
            normalizedKey.Replace('.', ':'),
        };

        var binding = BeepStreamHostConfiguration.FindBinding(normalizedKey);
        if (binding is not null)
        {
            foreach (var alias in binding.Aliases)
                candidateKeys.Add(alias);
        }

        switch (normalizedKey)
        {
            case "node.display.name":
                candidateKeys.Add("displayName");
                candidateKeys.Add("node:displayName");
                candidateKeys.Add("node:display:name");
                break;
            case "node.metrics.port":
                candidateKeys.Add("metricsPort");
                candidateKeys.Add("node:metricsPort");
                candidateKeys.Add("node:metrics:port");
                break;
            case "cluster.seeds":
                candidateKeys.Add("cluster:seeds");
                break;
            case "cluster.replication.factor":
                candidateKeys.Add("cluster:replicationFactor");
                candidateKeys.Add("cluster:replication:factor");
                break;
            case "http.enabled":
                candidateKeys.Add("http:enabled");
                break;
            case "http.port":
                candidateKeys.Add("http:port");
                break;
            case "http.health.enabled":
                candidateKeys.Add("http:health");
                candidateKeys.Add("http:health:enabled");
                break;
            case "storage.file.data.dir":
                candidateKeys.Add("storage:file:dataDir");
                candidateKeys.Add("storage:file:data:dir");
                break;
        }

        if (normalizedKey.EndsWith(".connection.string", StringComparison.OrdinalIgnoreCase))
        {
            var prefix = normalizedKey[..^".connection.string".Length].Replace('.', ':');
            candidateKeys.Add($"{prefix}:connectionString");
            candidateKeys.Add($"{prefix}:connection:string");
        }

        return candidateKeys.ToArray();
    }

    private static ProviderDescriptor DescribeProvider(IConfigurationProvider provider)
    {
        var typeName = provider.GetType().Name;
        var source = provider.GetType().GetProperty("Source")?.GetValue(provider);
        var path = source?.GetType().GetProperty("Path")?.GetValue(source) as string;
        var prefix = source?.GetType().GetProperty("Prefix")?.GetValue(source) as string;

        if (!string.IsNullOrWhiteSpace(path))
        {
            var fullPath = Path.GetFullPath(path);
            return new ProviderDescriptor(fullPath, fullPath, IsCommandLine: false, IsBeepEnvironment: false);
        }

        if (typeName.Contains("CommandLine", StringComparison.OrdinalIgnoreCase))
            return new ProviderDescriptor("Command line", null, IsCommandLine: true, IsBeepEnvironment: false);

        if (typeName.Contains("EnvironmentVariables", StringComparison.OrdinalIgnoreCase))
        {
            var isBeepEnvironment = string.Equals(prefix, "BEEP_", StringComparison.Ordinal);
            var label = string.IsNullOrWhiteSpace(prefix)
                ? "Environment variables"
                : $"{prefix}* environment";
            return new ProviderDescriptor(label, null, IsCommandLine: false, IsBeepEnvironment: isBeepEnvironment);
        }

        if (typeName.Contains("Memory", StringComparison.OrdinalIgnoreCase))
            return new ProviderDescriptor("In-memory defaults", null, IsCommandLine: false, IsBeepEnvironment: false);

        return new ProviderDescriptor(typeName, null, IsCommandLine: false, IsBeepEnvironment: false);
    }

    private static ConfigSourceState DetermineState(ProviderDescriptor descriptor, int winningKeyCount)
    {
        if (winningKeyCount > 0)
            return ConfigSourceState.Active;

        if (!string.IsNullOrWhiteSpace(descriptor.Path) && !File.Exists(descriptor.Path))
            return ConfigSourceState.Missing;

        if (descriptor.IsCommandLine || descriptor.IsBeepEnvironment)
            return ConfigSourceState.NoOverrides;

        return ConfigSourceState.Shadowed;
    }

    private sealed record ProviderDescriptor(string Label, string? Path, bool IsCommandLine, bool IsBeepEnvironment)
    {
        public bool IsDefaultNodeConfig(ISet<string> defaultPaths)
            => !string.IsNullOrWhiteSpace(Path) && defaultPaths.Contains(Path);
    }

    private sealed record ResolvedSource(IConfigurationProvider Provider, ProviderDescriptor Descriptor, string MatchedKey);

    private sealed class ReferenceEqualityComparer<T> : IEqualityComparer<T> where T : class
    {
        public static ReferenceEqualityComparer<T> Instance { get; } = new();

        public bool Equals(T? x, T? y) => ReferenceEquals(x, y);

        public int GetHashCode(T obj) => RuntimeHelpers.GetHashCode(obj);
    }
}