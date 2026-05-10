using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Cluster;

public sealed record ClusterNodeEditState(
    string Provider,
    string StorageValue,
    IReadOnlyList<string> Seeds,
    int ReplicationFactor);

public sealed record ClusterHostedPartitionRow(
    string TopicName,
    int PartitionId,
    string LeaderNodeId,
    IReadOnlyList<string> ReplicaNodeIds,
    IReadOnlyList<string> InSyncReplicaIds,
    long MessageCount,
    bool IsLeader,
    bool IsInSync)
{
    public bool IsUnderReplicated => ReplicaNodeIds.Count > InSyncReplicaIds.Count;
    public string RoleLabel => IsLeader ? "Leader" : "Replica";
}

public sealed record ClusterHostedPartitionLoadResult(
    IReadOnlyList<ClusterHostedPartitionRow> Rows,
    string? Warning);

public interface IClusterNodeDomainService
{
    ClusterNodeEditState CreateEditState(BeepStreamConfigFile? config, string? defaultProvider, int defaultReplicationFactor);
    BeepStreamConfigFile BuildEditedConfig(BeepStreamConfigFile? currentConfig, string nodeId, ClusterNodeEditState state);
    Task<ClusterHostedPartitionLoadResult> LoadHostedPartitionsAsync(string nodeId, int assignedPartitionCount, CancellationToken ct = default);
    string FormatUptime(TimeSpan? uptime, bool includeSecondsForShortDuration = false);
    Color GetRoleColor(string? role);
    Color GetStatusColor(string? status);
    string FormatStorageProvider(string? provider);
    string GetClusterTopologySummary(NodeSummaryDto node);
    string GetRoleGuidance(string? role);
    string GetInlineEditWarning(BeepStreamConfigFile? config);
    string[] GetClusterSeeds(BeepStreamConfigFile? config);
    string GetStorageDetail(BeepStreamConfigFile? config);
    string GetStorageLocationSummary(string? storageProvider, BeepStreamConfigFile? config);
    string GetPartitionHealthLabel(ClusterHostedPartitionRow row);
    Color GetPartitionHealthColor(ClusterHostedPartitionRow row);
}

public sealed class ClusterNodeDomainService(IStreamingAdminClient adminClient) : IClusterNodeDomainService
{
    public ClusterNodeEditState CreateEditState(BeepStreamConfigFile? config, string? defaultProvider, int defaultReplicationFactor)
    {
        var resolvedDefaultProvider = string.IsNullOrWhiteSpace(defaultProvider) ? "memory" : defaultProvider.Trim();
        var provider = (config?.GetString("storage.provider", resolvedDefaultProvider) ?? resolvedDefaultProvider)
            .Trim()
            .ToLowerInvariant();

        var storageValue = provider switch
        {
            "file" => config?.GetString("storage.file.data.dir", "./beep-data") ?? "./beep-data",
            "sqlite" => config?.GetString("storage.sqlite.connection.string", string.Empty) ?? string.Empty,
            "litedb" => config?.GetString("storage.litedb.connection.string", string.Empty) ?? string.Empty,
            "postgres" => config?.GetString("storage.postgres.connection.string", string.Empty) ?? string.Empty,
            "sqlserver" => config?.GetString("storage.sqlserver.connection.string", string.Empty) ?? string.Empty,
            "redis" => config?.GetString("storage.redis.connection.string", string.Empty) ?? string.Empty,
            _ => string.Empty,
        };

        return new ClusterNodeEditState(
            Provider: provider,
            StorageValue: storageValue,
            Seeds: config?.GetStringList("cluster.seeds") ?? [],
            ReplicationFactor: config?.GetInt("cluster.replication.factor", Math.Max(1, defaultReplicationFactor)) ?? Math.Max(1, defaultReplicationFactor));
    }

    public BeepStreamConfigFile BuildEditedConfig(BeepStreamConfigFile? currentConfig, string nodeId, ClusterNodeEditState state)
    {
        var config = currentConfig?.Clone() ?? new BeepStreamConfigFile();
        config.SetNormalized("nodeId", nodeId);

        var storageValue = UsesDataDirectory(state.Provider)
            ? string.IsNullOrWhiteSpace(state.StorageValue) ? "./beep-data" : state.StorageValue.Trim()
            : UsesConnectionString(state.Provider) && !string.IsNullOrWhiteSpace(state.StorageValue)
                ? state.StorageValue.Trim()
                : null;

        config.SetStorageProviderConfiguration(state.Provider, storageValue);

        if (state.Seeds.Count > 0)
        {
            config.Set("cluster.enabled", true);
            config.Set("cluster.seeds", string.Join(",", state.Seeds));
            config.Set("cluster.replication.factor", Math.Max(1, state.ReplicationFactor));
        }
        else
        {
            config.Set("cluster.enabled", false);
            config.Remove("cluster.seeds");
            config.Remove("cluster.replication.factor");
        }

        return config;
    }

    public async Task<ClusterHostedPartitionLoadResult> LoadHostedPartitionsAsync(string nodeId, int assignedPartitionCount, CancellationToken ct = default)
    {
        var topicsResult = await adminClient.GetTopicsAsync(page: 1, pageSize: 500, ct: ct).ConfigureAwait(false);
        if (!topicsResult.IsSuccess || topicsResult.Value is null)
        {
            return new ClusterHostedPartitionLoadResult([], topicsResult.ErrorMessage ?? "Failed to load topic metadata for hosted partitions.");
        }

        var topicNames = topicsResult.Value.Items
            .Select(topic => topic.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (topicNames.Length == 0)
            return new ClusterHostedPartitionLoadResult([], null);

        var detailResults = await Task.WhenAll(topicNames.Select(topicName => adminClient.GetTopicDetailAsync(topicName, ct))).ConfigureAwait(false);
        var rows = new List<ClusterHostedPartitionRow>();

        foreach (var detailResult in detailResults.Where(result => result.IsSuccess && result.Value is not null))
        {
            foreach (var partition in detailResult.Value!.Partitions)
            {
                var isLeader = string.Equals(partition.LeaderNodeId, nodeId, StringComparison.OrdinalIgnoreCase);
                var isReplica = partition.ReplicaNodeIds.Contains(nodeId, StringComparer.OrdinalIgnoreCase);
                if (!isLeader && !isReplica)
                    continue;

                rows.Add(new ClusterHostedPartitionRow(
                    TopicName: detailResult.Value.Name,
                    PartitionId: partition.PartitionId,
                    LeaderNodeId: partition.LeaderNodeId,
                    ReplicaNodeIds: partition.ReplicaNodeIds,
                    InSyncReplicaIds: partition.InSyncReplicaIds,
                    MessageCount: partition.MessageCount,
                    IsLeader: isLeader,
                    IsInSync: isLeader || partition.InSyncReplicaIds.Contains(nodeId, StringComparer.OrdinalIgnoreCase)));
            }
        }

        string? warning = null;
        var failedTopics = detailResults.Count(result => !result.IsSuccess || result.Value is null);
        if (failedTopics > 0)
            warning = $"Hosted partition details could not be loaded for {failedTopics} topic(s).";

        var orderedRows = rows
            .OrderBy(row => row.TopicName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.PartitionId)
            .ToList();

        if (orderedRows.Count == 0 && assignedPartitionCount > 0 && string.IsNullOrWhiteSpace(warning))
            warning = "This node reports assigned partitions, but detailed placement metadata was unavailable from the topic endpoints.";

        return new ClusterHostedPartitionLoadResult(orderedRows, warning);
    }

    public string FormatUptime(TimeSpan? uptime, bool includeSecondsForShortDuration = false)
    {
        if (uptime is null)
            return "—";

        if (uptime.Value.TotalDays >= 1)
            return $"{(int)uptime.Value.TotalDays}d {uptime.Value.Hours}h";

        if (uptime.Value.TotalHours >= 1)
            return $"{(int)uptime.Value.TotalHours}h {uptime.Value.Minutes}m";

        return includeSecondsForShortDuration
            ? $"{uptime.Value.Minutes}m {uptime.Value.Seconds}s"
            : $"{(int)uptime.Value.TotalMinutes}m";
    }

    public Color GetRoleColor(string? role) => role switch
    {
        "ControllerBroker" => Color.Warning,
        "Broker" => Color.Primary,
        "Observer" => Color.Info,
        _ => Color.Default,
    };

    public Color GetStatusColor(string? status) => status switch
    {
        "Running" or "RUNNING" => Color.Success,
        "Degraded" or "DEGRADED" => Color.Warning,
        _ => Color.Error,
    };

    public string FormatStorageProvider(string? provider)
        => string.IsNullOrWhiteSpace(provider) ? "Memory" : provider.Trim();

    public string GetClusterTopologySummary(NodeSummaryDto node)
        => node.ClusterSeedCount > 0
            ? $"{node.ClusterSeedCount} seed(s) / RF {Math.Max(1, node.ReplicationFactor)}"
            : "Standalone";

    public string GetRoleGuidance(string? role) => role switch
    {
        "ControllerBroker" => "This node is the single control-plane leader and can also host partitions.",
        "Observer" => "This node stays attached for passive, monitoring, or replay-oriented workloads.",
        _ => "This node handles normal data-plane traffic and partition hosting.",
    };

    public string GetInlineEditWarning(BeepStreamConfigFile? config)
        => RemoteNodeConfigEditScope.BuildWarningMessage(
            config,
            RemoteNodeConfigEditScope.InlineManagedKeys,
            "This quick editor only updates storage and cluster seed settings for the selected registered node.");

    public string[] GetClusterSeeds(BeepStreamConfigFile? config)
        => config?.GetStringList("cluster.seeds") ?? Array.Empty<string>();

    public string GetStorageDetail(BeepStreamConfigFile? config)
    {
        if (config is null)
            return "No persisted config file was returned for this node.";

        var provider = (config.GetString("storage.provider", "memory") ?? "memory").Trim().ToLowerInvariant();
        return provider switch
        {
            "file" => config.GetString("storage.file.data.dir", "./beep-data") ?? "./beep-data",
            "sqlite" => config.GetString("storage.sqlite.connection.string", "—") ?? "—",
            "litedb" => config.GetString("storage.litedb.connection.string", "—") ?? "—",
            "postgres" => config.GetString("storage.postgres.connection.string", "—") ?? "—",
            "sqlserver" => config.GetString("storage.sqlserver.connection.string", "—") ?? "—",
            "redis" => config.GetString("storage.redis.connection.string", "—") ?? "—",
            _ => "In-memory provider with no extra persisted storage settings.",
        };
    }

    public string GetStorageLocationSummary(string? storageProvider, BeepStreamConfigFile? config)
        => storageProvider?.ToLowerInvariant() switch
        {
            "file" => config?.GetString("storage.file.data.dir") ?? "Not configured",
            "memory" => "No persisted storage location",
            "sqlite" or "litedb" or "postgres" or "sqlserver" or "redis" => "Configured through the persisted node config",
            _ => "Storage target unavailable",
        };

    public string GetPartitionHealthLabel(ClusterHostedPartitionRow row)
    {
        if (!row.IsLeader && !row.IsInSync)
            return "Out of sync";

        if (row.IsUnderReplicated)
            return "Under-replicated";

        return "Healthy";
    }

    public Color GetPartitionHealthColor(ClusterHostedPartitionRow row)
    {
        if (!row.IsLeader && !row.IsInSync)
            return Color.Error;

        if (row.IsUnderReplicated)
            return Color.Warning;

        return Color.Success;
    }

    private static bool UsesDataDirectory(string provider)
        => string.Equals(provider, "file", StringComparison.OrdinalIgnoreCase);

    private static bool UsesConnectionString(string provider)
        => provider is "sqlite" or "litedb" or "postgres" or "sqlserver" or "redis";
}