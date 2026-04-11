using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

public sealed class NodeRuntimeProfileFacade : INodeRuntimeProfileFacade
{
    private static readonly IReadOnlySet<string> KnownProviders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "memory",
        "inmemory",
        "file",
        "sqlite",
        "litedb",
        "sqlserver",
        "postgres",
        "redis",
    };

    private readonly IStorageOperationsFacade _storageOperationsFacade;
    private readonly IStreamStorageProvider _activeStorageProvider;

    public NodeRuntimeProfileFacade(
        IStorageOperationsFacade storageOperationsFacade,
        IStreamStorageProvider activeStorageProvider)
    {
        _storageOperationsFacade = storageOperationsFacade ?? throw new ArgumentNullException(nameof(storageOperationsFacade));
        _activeStorageProvider = activeStorageProvider ?? throw new ArgumentNullException(nameof(activeStorageProvider));
    }

    public async Task<OperatorActionResult<NodeRuntimeProfileSnapshot>> LoadAsync(
        string? configPath = null,
        CancellationToken ct = default)
    {
        try
        {
            var (config, effectivePath, sources, warnings) = await LoadConfigAsync(configPath, ct).ConfigureAwait(false);
            var snapshot = CreateSnapshot(config, effectivePath, previewJson: null, requiresRestart: false, sources);
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Success(
                snapshot,
                sources.Count == 0
                    ? "Loaded default runtime profile (no persisted config files were found)."
                    : $"Loaded runtime profile from {sources.Count} config source(s).",
                warnings: warnings);
        }
        catch (FileNotFoundException ex)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.NotFound(
                "Runtime profile file was not found.",
                ex.Message);
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Cancelled("Runtime profile lookup was cancelled.");
        }
        catch (Exception ex)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Unexpected(
                "Failed to load the runtime profile.",
                ex.Message);
        }
    }

    public async Task<OperatorActionResult<NodeRuntimeProfileSnapshot>> ApplyProfileAsync(
        ApplyNodeRuntimeProfileRequest request,
        CancellationToken ct = default)
    {
        var validationIssues = ValidateProfileRequest(request.Profile, request.OutputPath);
        if (validationIssues.Count > 0)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.ValidationFailed(
                "Runtime profile request is invalid.",
                validationIssues.ToArray());
        }

        try
        {
            var outputPath = Path.GetFullPath(request.OutputPath);
            var config = BuildConfig(request.Profile);
            var warnings = BuildPrecedenceWarnings(outputPath);
            var previewJson = config.ToJson();

            if (!request.DryRun)
                await config.SaveJsonAsync(outputPath, ct).ConfigureAwait(false);

            warnings = AppendRestartWarning(warnings);

            var snapshot = CreateSnapshot(
                config,
                outputPath,
                request.DryRun ? previewJson : null,
                requiresRestart: true,
                request.DryRun ? Array.Empty<string>() : new[] { outputPath });

            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Success(
                snapshot,
                request.DryRun
                    ? $"Prepared runtime profile preview for {outputPath}."
                    : $"Saved runtime profile to {outputPath}.",
                warnings);
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Cancelled("Runtime profile apply was cancelled.");
        }
        catch (Exception ex)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Unexpected(
                "Failed to persist the runtime profile.",
                ex.Message);
        }
    }

    public async Task<OperatorActionResult<NodeRuntimeProfileSnapshot>> SetValueAsync(
        SetNodeRuntimeConfigValueRequest request,
        CancellationToken ct = default)
    {
        var validationIssues = ValidateSetValueRequest(request);
        if (validationIssues.Count > 0)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.ValidationFailed(
                "Node runtime config update is invalid.",
                validationIssues.ToArray());
        }

        try
        {
            var configPath = Path.GetFullPath(request.ConfigPath ?? BeepStreamConfigFile.GetUserNodeConfigPath());
            var config = File.Exists(configPath)
                ? await BeepStreamConfigFile.LoadJsonAsync(configPath, ct).ConfigureAwait(false)
                : new BeepStreamConfigFile();

            var warnings = BuildPrecedenceWarnings(configPath);
            var normalizedKey = BeepStreamConfigFile.NormalizeKey(request.Key);
            var value = string.IsNullOrWhiteSpace(request.Value) ? null : request.Value.Trim();

            if (normalizedKey.Equals("storage.provider", StringComparison.OrdinalIgnoreCase))
            {
                if (value is null)
                {
                    config.SetStorageProviderConfiguration(null);
                }
                else
                {
                    var normalizedProvider = BeepStreamConfigFile.NormalizeProviderName(value)!;
                    var existingConnection = config.GetStorageConnectionValue(normalizedProvider);
                    config.SetStorageProviderConfiguration(normalizedProvider, existingConnection);

                    if (!normalizedProvider.Equals("memory", StringComparison.OrdinalIgnoreCase)
                        && string.IsNullOrWhiteSpace(existingConnection))
                    {
                        warnings = warnings.Concat(new[]
                        {
                            $"Provider '{normalizedProvider}' does not yet have a configured connection/data directory. Set its provider-specific setting or use 'storage switch --connection'."
                        }).ToArray();
                    }
                }
            }
            else if (value is null)
            {
                config.Remove(normalizedKey);
            }
            else
            {
                config.Set(normalizedKey, value);
            }

            warnings = AppendRestartWarning(warnings);
            await config.SaveJsonAsync(configPath, ct).ConfigureAwait(false);

            var snapshot = CreateSnapshot(config, configPath, previewJson: null, requiresRestart: true, new[] { configPath });
            var action = value is null ? "Removed" : "Updated";
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Success(
                snapshot,
                $"{action} '{normalizedKey}' in {configPath}.",
                warnings);
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Cancelled("Node runtime config update was cancelled.");
        }
        catch (Exception ex)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Unexpected(
                "Failed to update the runtime config.",
                ex.Message);
        }
    }

    public async Task<OperatorActionResult<NodeRuntimeProfileSnapshot>> SwitchStorageProviderAsync(
        SwitchNodeStorageProviderRequest request,
        IProgress<OperatorProgressUpdate>? progress = null,
        CancellationToken ct = default)
    {
        var validationIssues = ValidateSwitchRequest(request);
        if (validationIssues.Count > 0)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.ValidationFailed(
                "Storage switch request is invalid.",
                validationIssues.ToArray());
        }

        var providerName = BeepStreamConfigFile.NormalizeProviderName(request.Provider)!;
        var configPath = Path.GetFullPath(request.ConfigPath ?? BeepStreamConfigFile.GetUserNodeConfigPath());

        try
        {
            var config = File.Exists(configPath)
                ? await BeepStreamConfigFile.LoadJsonAsync(configPath, ct).ConfigureAwait(false)
                : new BeepStreamConfigFile();

            var existingProvider = BeepStreamConfigFile.NormalizeProviderName(config.GetString("storage.provider") ?? config.GetString("storage.type"));
            var connectionValue = string.IsNullOrWhiteSpace(request.Connection)
                ? config.GetStorageConnectionValue(providerName)
                : request.Connection.Trim();

            if (!providerName.Equals("memory", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrWhiteSpace(connectionValue))
            {
                return OperatorActionResult<NodeRuntimeProfileSnapshot>.ValidationFailed(
                    "Storage switch request is invalid.",
                    new OperatorValidationIssue(nameof(request.Connection), $"Provider '{providerName}' requires a connection string or data directory."));
            }

            if (!request.Hot
                && string.Equals(existingProvider, providerName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(config.GetStorageConnectionValue(providerName), connectionValue, StringComparison.Ordinal))
            {
                var current = CreateSnapshot(config, configPath, previewJson: null, requiresRestart: true, new[] { configPath });
                return OperatorActionResult<NodeRuntimeProfileSnapshot>.Success(
                    current,
                    $"Storage provider '{providerName}' is already active.",
                    warnings: AppendRestartWarning(BuildPrecedenceWarnings(configPath)),
                    isNoOp: true);
            }

            var warnings = BuildPrecedenceWarnings(configPath);
            if (request.Hot)
            {
                await using var destination = ResolveDestinationProvider(providerName, connectionValue);

                var migrationResult = await _storageOperationsFacade.MigrateAsync(
                    new StorageMigrationRequest(_activeStorageProvider, destination),
                    progress,
                    ct).ConfigureAwait(false);

                if (!migrationResult.IsSuccess)
                {
                    return OperatorActionResult<NodeRuntimeProfileSnapshot>.Failure(
                        migrationResult.Summary,
                        migrationResult.ErrorCategory,
                        migrationResult.Detail,
                        migrationResult.Warnings,
                        migrationResult.ValidationIssues);
                }

                warnings = warnings.Concat(migrationResult.Warnings).ToArray();
                warnings = warnings.Concat(new[] { "Live data migration completed before the config update." }).ToArray();
            }

            config.SetStorageProviderConfiguration(providerName, connectionValue);
            warnings = AppendRestartWarning(warnings);
            await config.SaveJsonAsync(configPath, ct).ConfigureAwait(false);

            var snapshot = CreateSnapshot(config, configPath, previewJson: null, requiresRestart: true, new[] { configPath });
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Success(
                snapshot,
                $"Switched storage provider to '{providerName}' in {configPath}.",
                warnings);
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Cancelled("Storage switch was cancelled.");
        }
        catch (Exception ex)
        {
            return OperatorActionResult<NodeRuntimeProfileSnapshot>.Unexpected(
                "Failed to switch the storage provider.",
                ex.Message);
        }
    }

    private static BeepStreamConfigFile BuildConfig(NodeRuntimeProfileDefinition profile)
        => NodeRuntimeProfileConfigMapper.BuildConfig(profile);

    private static NodeRuntimeProfileSnapshot CreateSnapshot(
        BeepStreamConfigFile config,
        string? configPath,
        string? previewJson,
        bool requiresRestart,
        IReadOnlyList<string>? sources)
    {
        var storageProvider = BeepStreamConfigFile.NormalizeProviderName(config.GetString("storage.provider") ?? config.GetString("storage.type")) ?? "memory";
        return new NodeRuntimeProfileSnapshot(
            NodeId: config.GetString("node.id") ?? string.Empty,
            DisplayName: config.GetString("node.display.name"),
            Role: config.GetString("node.role"),
            StorageProvider: storageProvider,
            StorageConnectionOrDataDir: config.GetStorageConnectionValue(storageProvider),
            ClusterEnabled: config.GetBool("cluster.enabled", false),
            ClusterSeeds: config.GetStringList("cluster.seeds"),
            ReplicationFactor: Math.Max(1, config.GetInt("cluster.replication.factor", 1)),
            HttpEnabled: config.GetBool("http.enabled", false),
            HttpPort: config.ContainsKey("http.port") ? config.GetInt("http.port") : null,
            HealthEnabled: config.GetBool("http.health.enabled", false),
            ConfigPath: configPath,
            PreviewJson: previewJson,
            RequiresRestart: requiresRestart,
            EffectiveSources: sources);
    }

    private static async Task<(BeepStreamConfigFile Config, string? EffectivePath, IReadOnlyList<string> Sources, IReadOnlyList<string> Warnings)> LoadConfigAsync(
        string? configPath,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(configPath))
        {
            var fullPath = Path.GetFullPath(configPath);
            var report = await BeepStreamConfigFile.LoadJsonWithDiagnosticsAsync(fullPath, ct).ConfigureAwait(false);
            return (report.Config, fullPath, new[] { fullPath }, report.Warnings);
        }

        var sources = new List<string>();
        var warnings = new List<string>();
        var merged = new BeepStreamConfigFile();
        string? effectivePath = null;

        foreach (var path in BeepStreamConfigFile.GetDefaultNodeConfigSearchPaths())
        {
            var fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath))
                continue;

            var report = await BeepStreamConfigFile.LoadJsonWithDiagnosticsAsync(fullPath, ct).ConfigureAwait(false);
            merged.MergeFrom(report.Config);
            warnings.AddRange(report.Warnings);
            sources.Add(fullPath);
            effectivePath = fullPath;
        }

        if (sources.Count > 1)
        {
            warnings.Add($"Multiple node-config files were merged in precedence order. Later sources override earlier ones: {string.Join(" -> ", sources)}.");
        }

        return (merged, effectivePath, sources, warnings);
    }

    private static IStreamStorageProvider ResolveDestinationProvider(string providerName, string? connectionValue)
    {
        var cfg = new BeepStreamConfigFile();
        cfg.SetStorageProviderConfiguration(providerName, connectionValue);

        var options = new BeepStreamingOptions { StorageProviderName = providerName };
        BeepStreaming.ResolveProviders(options, cfg);

        return options.StorageProvider
            ?? throw new InvalidOperationException($"No factory registered for provider '{providerName}'.");
    }

    private static List<OperatorValidationIssue> ValidateProfileRequest(NodeRuntimeProfileDefinition profile, string outputPath)
    {
        var issues = new List<OperatorValidationIssue>();

        if (string.IsNullOrWhiteSpace(outputPath))
            issues.Add(new OperatorValidationIssue(nameof(outputPath), "Output path is required."));

        if (string.IsNullOrWhiteSpace(profile.NodeId))
            issues.Add(new OperatorValidationIssue(nameof(profile.NodeId), "Node ID is required."));

        if (string.IsNullOrWhiteSpace(profile.Role))
            issues.Add(new OperatorValidationIssue(nameof(profile.Role), "Node role is required."));

        ValidateProvider(profile.StorageProvider, nameof(profile.StorageProvider), issues);

        var providerName = BeepStreamConfigFile.NormalizeProviderName(profile.StorageProvider);
        if (RequiresConnection(providerName) && string.IsNullOrWhiteSpace(profile.StorageConnectionOrDataDir))
        {
            issues.Add(new OperatorValidationIssue(
                nameof(profile.StorageConnectionOrDataDir),
                $"Provider '{providerName}' requires a connection string or data directory."));
        }

        if (profile.ReplicationFactor < 1)
        {
            issues.Add(new OperatorValidationIssue(
                nameof(profile.ReplicationFactor),
                "Replication factor must be at least 1."));
        }

        if (profile.HttpEnabled && profile.HttpPort <= 0)
        {
            issues.Add(new OperatorValidationIssue(
                nameof(profile.HttpPort),
                "HTTP port must be greater than zero when HTTP is enabled."));
        }

        return issues;
    }

    private static List<OperatorValidationIssue> ValidateSetValueRequest(SetNodeRuntimeConfigValueRequest request)
    {
        var issues = new List<OperatorValidationIssue>();

        if (string.IsNullOrWhiteSpace(request.Key))
            issues.Add(new OperatorValidationIssue(nameof(request.Key), "Config key is required."));

        if (issues.Count > 0)
            return issues;

        var normalizedKey = BeepStreamConfigFile.NormalizeKey(request.Key);
        var value = string.IsNullOrWhiteSpace(request.Value) ? null : request.Value.Trim();

        if (normalizedKey.Equals("storage.provider", StringComparison.OrdinalIgnoreCase) && value is not null)
            ValidateProvider(value, nameof(request.Value), issues);

        if ((normalizedKey.Equals("http.port", StringComparison.OrdinalIgnoreCase)
            || normalizedKey.Equals("node.metrics.port", StringComparison.OrdinalIgnoreCase))
            && value is not null
            && (!int.TryParse(value, out var port) || port <= 0))
        {
            issues.Add(new OperatorValidationIssue(nameof(request.Value), "Port values must be positive integers."));
        }

        if (normalizedKey.Equals("cluster.replication.factor", StringComparison.OrdinalIgnoreCase)
            && value is not null
            && (!int.TryParse(value, out var factor) || factor < 1))
        {
            issues.Add(new OperatorValidationIssue(nameof(request.Value), "Replication factor must be at least 1."));
        }

        if ((normalizedKey.Equals("cluster.enabled", StringComparison.OrdinalIgnoreCase)
            || normalizedKey.Equals("http.enabled", StringComparison.OrdinalIgnoreCase)
            || normalizedKey.Equals("http.health.enabled", StringComparison.OrdinalIgnoreCase))
            && value is not null
            && !bool.TryParse(value, out _))
        {
            issues.Add(new OperatorValidationIssue(nameof(request.Value), "Boolean settings must be 'true' or 'false'."));
        }

        return issues;
    }

    private static List<OperatorValidationIssue> ValidateSwitchRequest(SwitchNodeStorageProviderRequest request)
    {
        var issues = new List<OperatorValidationIssue>();

        if (string.IsNullOrWhiteSpace(request.Provider))
        {
            issues.Add(new OperatorValidationIssue(nameof(request.Provider), "Provider is required."));
            return issues;
        }

        ValidateProvider(request.Provider, nameof(request.Provider), issues);
        return issues;
    }

    private static void ValidateProvider(string? providerName, string fieldName, ICollection<OperatorValidationIssue> issues)
    {
        var normalizedProvider = BeepStreamConfigFile.NormalizeProviderName(providerName);
        if (string.IsNullOrWhiteSpace(normalizedProvider) || !KnownProviders.Contains(normalizedProvider))
        {
            issues.Add(new OperatorValidationIssue(
                fieldName,
                $"Provider must be one of {string.Join(", ", KnownProviders.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))}."));
        }
    }

    private static bool RequiresConnection(string? providerName)
        => !string.IsNullOrWhiteSpace(providerName)
           && !providerName.Equals("memory", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<string> BuildPrecedenceWarnings(string configPath)
    {
        var warnings = new List<string>();
        var fullConfigPath = Path.GetFullPath(configPath);
        var userConfigPath = Path.GetFullPath(BeepStreamConfigFile.GetUserNodeConfigPath());

        if (!PathsEqual(fullConfigPath, userConfigPath))
        {
            warnings.Add(
                $"Console mutation commands default to {userConfigPath}. Changes written to {fullConfigPath} will not be updated by those commands unless you pass an explicit config path.");

            if (File.Exists(userConfigPath))
            {
            warnings.Add(
                $"{userConfigPath} loads after {fullConfigPath} and can override this change during host startup.");
            }
        }

        return warnings;
    }

    private static IReadOnlyList<string> AppendRestartWarning(IReadOnlyList<string> warnings)
    {
        if (warnings.Contains("Restart the node for the change to take effect.", StringComparer.OrdinalIgnoreCase))
            return warnings;

        return warnings.Concat(new[] { "Restart the node for the change to take effect." }).ToArray();
    }

    private static bool PathsEqual(string left, string right)
        => string.Equals(
            Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}