using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

internal static class NodeConfigPersistence
{
    public static Dictionary<string, string> BuildStorageConfig(BeepStreamConfigFile config, string provider)
    {
        var storage = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        switch (NormalizeStorageProvider(provider))
        {
            case "file":
                AddIfValue(storage, "dataDir", config.GetString("storage.file.data.dir"));
                break;
            case "sqlite":
                AddIfValue(storage, "connectionString", config.GetString("storage.sqlite.connection.string"));
                break;
            case "litedb":
                AddIfValue(storage, "connectionString", config.GetString("storage.litedb.connection.string"));
                break;
            case "postgres":
                AddIfValue(storage, "connectionString", config.GetString("storage.postgres.connection.string"));
                break;
            case "sqlserver":
                AddIfValue(storage, "connectionString", config.GetString("storage.sqlserver.connection.string"));
                break;
            case "redis":
                AddIfValue(storage, "connectionString", config.GetString("storage.redis.connection.string"));
                break;
        }

        return storage;
    }

    public static Dictionary<string, string> BuildStorageConfig(string provider, string fileDataDir, string connectionString)
    {
        var storage = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        switch (NormalizeStorageProvider(provider))
        {
            case "file":
                storage["dataDir"] = string.IsNullOrWhiteSpace(fileDataDir) ? "./beep-data" : fileDataDir.Trim();
                break;

            case "sqlite":
            case "litedb":
            case "postgres":
            case "sqlserver":
            case "redis":
                if (!string.IsNullOrWhiteSpace(connectionString))
                    storage["connectionString"] = connectionString.Trim();
                break;
        }

        return storage;
    }

    public static (string FileDataDir, string StorageConnectionString) ReadStorageFields(IReadOnlyDictionary<string, string> storageConfig)
    {
        var fileDataDir = storageConfig.TryGetValue("dataDir", out var dataDir) && !string.IsNullOrWhiteSpace(dataDir)
            ? dataDir
            : "./beep-data";

        var storageConnectionString = storageConfig.TryGetValue("connectionString", out var connectionString)
            ? connectionString
            : string.Empty;

        return (fileDataDir, storageConnectionString);
    }

    public static BeepStreamConfigFile BuildConfigForPersistence(
        string nodeId,
        NodeSpec spec,
        BeepStreamConfigFile? loadedConfig,
        string fileDataDir,
        string connectionString)
    {
        var config = loadedConfig?.Clone() ?? new BeepStreamConfigFile();
        var storageProvider = NormalizeStorageProvider(spec.StorageProvider);
        var clusterId = NormalizeOptional(spec.ClusterId);

        config.SetNormalized("nodeId", nodeId);
        config.SetNormalized("role", spec.Role);

        if (clusterId is not null)
            config.SetNormalized("cluster.id", clusterId);
        else if (loadedConfig is null)
            config.Remove("cluster.id");

        if (spec.Port > 0)
        {
            config.Set("node.metrics.port", spec.Port);
            config.Set("http.port", spec.Port);
            config.Set("http.enabled", true);
        }
        else
        {
            config.Remove("node.metrics.port");
            config.Remove("http.port");
            config.Remove("http.enabled");
        }

        var storageValue = storageProvider switch
        {
            "file" => fileDataDir,
            "sqlite" or "litedb" or "postgres" or "sqlserver" or "redis" => connectionString,
            _ => null,
        };
        config.SetStorageProviderConfiguration(storageProvider, storageValue);

        if (spec.ClusterSeeds is { Length: > 0 })
        {
            config.Set("cluster.enabled", true);
            config.Set("cluster.seeds", string.Join(",", spec.ClusterSeeds));
            config.Set("cluster.replication.factor", Math.Max(1, spec.ReplicationFactor));
        }
        else
        {
            config.Set("cluster.enabled", false);
            config.Remove("cluster.seeds");
            config.Remove("cluster.replication.factor");
        }

        return config;
    }

    public static string BuildUrl(string? host, int port)
    {
        if (string.IsNullOrWhiteSpace(host))
            return port > 0 ? $"http://localhost:{port}" : string.Empty;

        return port > 0 ? $"http://{host}:{port}" : $"http://{host}";
    }

    private static string NormalizeStorageProvider(string? provider)
        => string.IsNullOrWhiteSpace(provider) ? "memory" : provider.Trim().ToLowerInvariant();

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void AddIfValue(IDictionary<string, string> storage, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            storage[key] = value;
    }
}