using Microsoft.Extensions.Configuration;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Shared;

internal sealed record DemoNodeOptions(
    string ConfigFile,
    IConfiguration Configuration,
    string NodeId,
    string Role,
    int MetricsPort,
    string AdminHost,
    string AdminBaseUrl,
    bool IsLeader,
    string StorageProvider,
    string StorageDataDir)
{
    public string InfoUrl => $"{AdminBaseUrl}/info";
    public string HealthUrl => $"{AdminBaseUrl}/health";
}

internal static class DemoConfig
{
    public static DemoNodeOptions Load(string defaultConfigFile = "beep-node.json")
    {
        var configFile = Environment.GetEnvironmentVariable("BEEP_configFile") ?? defaultConfigFile;

        var configuration = new ConfigurationBuilder()
            .AddJsonFile(configFile, optional: true, reloadOnChange: false)
            .AddEnvironmentVariables("BEEP_")
            .Build();

        var nodeId = configuration["nodeId"]
                     ?? $"node-{Environment.MachineName.ToLowerInvariant()}";
        var role = configuration["role"] ?? "Broker";
        var metricsPort = int.TryParse(configuration["metricsPort"], out var port) ? port : 9090;
        var adminHost = configuration["adminHost"] ?? "localhost";
        var adminBaseUrl = $"http://{adminHost}:{metricsPort}";
        var isLeader = role.Equals("ControllerBroker", StringComparison.OrdinalIgnoreCase);
        var storageProvider = configuration["storageProvider"] ?? "memory";
        var storageDataDir = configuration["storage:file:dataDir"] ?? "(default)";

        return new DemoNodeOptions(
            ConfigFile: configFile,
            Configuration: configuration,
            NodeId: nodeId,
            Role: role,
            MetricsPort: metricsPort,
            AdminHost: adminHost,
            AdminBaseUrl: adminBaseUrl,
            IsLeader: isLeader,
            StorageProvider: storageProvider,
            StorageDataDir: storageDataDir);
    }
}