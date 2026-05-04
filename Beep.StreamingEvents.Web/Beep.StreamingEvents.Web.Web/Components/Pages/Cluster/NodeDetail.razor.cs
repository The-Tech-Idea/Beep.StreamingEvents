using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public sealed partial class NodeDetail
{
    [Parameter] public string NodeId { get; set; } = string.Empty;

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private NodeSummaryDto? _node;
    private NodeHealthDto? _nodeHealth;
    private BeepStreamConfigFile? _config;
    private readonly AuditLogFilter _activityFilter = new();
    private List<BreadcrumbItem> _breadcrumbs = [];
    private bool _isLoading;
    private bool _isLoadingActivity;
    private bool _isWorking;
    private bool _isEditingConfig;
    private bool _isSavingConfig;
    private string? _error;
    private string? _configSaveError;
    private string? _activityWarning;
    private string? _healthWarning;
    private string? _partitionWarning;
    private string? _loadedNodeId;
    private List<HostedPartitionRow> _hostedPartitions = [];
    private IReadOnlyList<AuditLogEntryDto> _recentActivity = [];
    private int _activityPage = 1;
    private int _activityTotalCount;
    private string _editProvider = "memory";
    private string _editStorageValue = string.Empty;
    private List<string> _editSeeds = [];
    private string _editNewSeed = string.Empty;
    private int _editReplicationFactor = 1;

    private const int ActivityPageSize = 10;

    private IReadOnlyList<KeyValuePair<string, string>> ConfigRows =>
        _config?.Properties
            .OrderBy(property => property.Key, StringComparer.OrdinalIgnoreCase)
            .ToList()
        ?? [];

    private bool EditUsesDataDirectory => _editProvider == "file";
    private bool EditUsesConnectionString => _editProvider is "sqlite" or "litedb" or "postgres" or "sqlserver" or "redis";
    private TimeSpan? EffectiveUptime => _nodeHealth is { Uptime: { } uptime } && uptime > TimeSpan.Zero ? uptime : _node?.Uptime;
    private int ActivityTotalPages => Math.Max(1, (int)Math.Ceiling(_activityTotalCount / (double)ActivityPageSize));
    private bool CanLoadNextActivityPage => !_isLoadingActivity && _activityPage < ActivityTotalPages;
    private bool CanLoadPreviousActivityPage => !_isLoadingActivity && _activityPage > 1;
    private bool HasActivityFilters =>
        !string.IsNullOrWhiteSpace(_activityFilter.Principal) ||
        !string.IsNullOrWhiteSpace(_activityFilter.Action) ||
        !string.IsNullOrWhiteSpace(_activityFilter.Result);
    private int LeaderPartitionCount => _hostedPartitions.Count(row => row.IsLeader);
    private int ReplicaPartitionCount => _hostedPartitions.Count(row => !row.IsLeader);
    private int LaggingReplicaCount => _hostedPartitions.Count(row => !row.IsLeader && !row.IsInSync);
    private string RuntimeStatusLabel => !string.IsNullOrWhiteSpace(_nodeHealth?.Status) ? _nodeHealth!.Status : _node?.Status ?? "Unknown";
    private string StorageLocationSummary => GetStorageLocationSummary(_node?.StorageProvider, _config);
    private string LastHealthSampleLabel => _nodeHealth is null ? "—" : _nodeHealth.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
    private string RecentActivitySummary => _activityTotalCount switch
    {
        0 => HasActivityFilters
            ? "No node activity matches the current filters."
            : "No recent node activity has been recorded for this node yet.",
        1 => "1 matching activity entry",
        _ => $"{_activityTotalCount:N0} matching activity entries",
    };

    protected override async Task OnParametersSetAsync()
    {
        if (string.Equals(_loadedNodeId, NodeId, StringComparison.Ordinal))
            return;

        _loadedNodeId = NodeId;
        _breadcrumbs = BreadcrumbFactory.NodeDetail(NodeId);
        await LoadNodeAsync();
    }

    private async Task LoadNodeAsync()
    {
        _isLoading = true;
        _error = null;
        _configSaveError = null;
        _isEditingConfig = false;
        _isSavingConfig = false;
        _activityWarning = null;
        _activityFilter.Principal = null;
        _activityFilter.Action = null;
        _activityFilter.Result = null;
        _activityPage = 1;
        _activityTotalCount = 0;
        _nodeHealth = null;
        _healthWarning = null;
        _partitionWarning = null;
        _hostedPartitions = [];
        _recentActivity = [];
        try
        {
            var nodesResult = await AdminClient.GetNodesAsync();
            if (nodesResult.IsSuccess && nodesResult.Value is not null)
                _node = nodesResult.Value.FirstOrDefault(n => n.NodeId == NodeId);

            if (_node is null)
            {
                _error = $"Node '{NodeId}' was not found.";
                return;
            }

            var configResult = await AdminClient.AdminGetNodeConfigAsync(NodeId);
            if (configResult.IsSuccess && configResult.Value is not null)
                _config = configResult.Value;

            var nodeHealthResult = await AdminClient.GetNodeHealthAsync();
            if (nodeHealthResult.IsSuccess && nodeHealthResult.Value is not null)
            {
                _nodeHealth = nodeHealthResult.Value
                    .FirstOrDefault(health => string.Equals(health.NodeId, NodeId, StringComparison.OrdinalIgnoreCase));

                if (_nodeHealth is null)
                    _healthWarning = $"Runtime health data is not available for node '{NodeId}' yet.";
            }
            else
            {
                _healthWarning = nodeHealthResult.ErrorMessage ?? "Runtime health data could not be loaded for this node.";
            }

            await LoadHostedPartitionsAsync();
            await LoadRecentActivityAsync();
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void StartConfigEdit()
    {
        var config = _config ?? new BeepStreamConfigFile();
        var defaultProvider = string.IsNullOrWhiteSpace(_node?.StorageProvider) ? "memory" : _node!.StorageProvider;

        _editProvider = (config.GetString("storage.provider", defaultProvider) ?? defaultProvider).Trim().ToLowerInvariant();
        _editReplicationFactor = config.GetInt("cluster.replication.factor", Math.Max(1, _node?.ReplicationFactor ?? 1));
        _editSeeds = new List<string>(config.GetStringList("cluster.seeds"));
        _editStorageValue = _editProvider switch
        {
            "file" => config.GetString("storage.file.data.dir", "./beep-data") ?? "./beep-data",
            "sqlite" => config.GetString("storage.sqlite.connection.string", string.Empty) ?? string.Empty,
            "litedb" => config.GetString("storage.litedb.connection.string", string.Empty) ?? string.Empty,
            "postgres" => config.GetString("storage.postgres.connection.string", string.Empty) ?? string.Empty,
            "sqlserver" => config.GetString("storage.sqlserver.connection.string", string.Empty) ?? string.Empty,
            "redis" => config.GetString("storage.redis.connection.string", string.Empty) ?? string.Empty,
            _ => string.Empty,
        };
        _editNewSeed = string.Empty;
        _configSaveError = null;
        _isEditingConfig = true;
    }

    private void CancelConfigEdit()
    {
        _isEditingConfig = false;
        _configSaveError = null;
    }

    private void AddSeed()
    {
        var seed = _editNewSeed.Trim().TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(seed) &&
            !_editSeeds.Contains(seed, StringComparer.OrdinalIgnoreCase))
            _editSeeds.Add(seed);

        _editNewSeed = string.Empty;
    }

    private void RemoveSeed(string seed) => _editSeeds.Remove(seed);

    private async Task SaveConfigAsync()
    {
        if (_node is null)
            return;

        _configSaveError = null;
        _isSavingConfig = true;
        StateHasChanged();

        try
        {
            var updatedConfig = BuildEditedConfig();
            var saveResult = await AdminClient.AdminSaveNodeConfigAsync(NodeId, updatedConfig);
            if (!saveResult.IsSuccess)
            {
                _configSaveError = saveResult.ErrorMessage ?? "Failed to save node configuration.";
                return;
            }

            _config = updatedConfig;
            _node = _node with
            {
                StorageProvider = _editProvider,
                ClusterSeedCount = _editSeeds.Count,
                ReplicationFactor = _editSeeds.Count == 0 ? 1 : _editReplicationFactor,
            };

            _isEditingConfig = false;
            Snackbar.Add($"Node {NodeId} configuration saved.", Severity.Success);
        }
        catch (Exception ex)
        {
            _configSaveError = ex.Message;
        }
        finally
        {
            _isSavingConfig = false;
        }
    }

    private BeepStreamConfigFile BuildEditedConfig()
    {
        var config = _config?.Clone() ?? new BeepStreamConfigFile();
        config.SetNormalized("nodeId", NodeId);

        var storageValue = EditUsesDataDirectory
            ? string.IsNullOrWhiteSpace(_editStorageValue) ? "./beep-data" : _editStorageValue.Trim()
            : EditUsesConnectionString && !string.IsNullOrWhiteSpace(_editStorageValue)
                ? _editStorageValue.Trim()
                : null;

        config.SetStorageProviderConfiguration(_editProvider, storageValue);

        if (_editSeeds.Count > 0)
        {
            config.Set("cluster.enabled", true);
            config.Set("cluster.seeds", string.Join(",", _editSeeds));
            config.Set("cluster.replication.factor", Math.Max(1, _editReplicationFactor));
        }
        else
        {
            config.Set("cluster.enabled", false);
            config.Remove("cluster.seeds");
            config.Remove("cluster.replication.factor");
        }

        return config;
    }

    private async Task LoadHostedPartitionsAsync()
    {
        _hostedPartitions = [];
        _partitionWarning = null;

        var topicsResult = await AdminClient.GetTopicsAsync(page: 1, pageSize: 500);
        if (!topicsResult.IsSuccess || topicsResult.Value is null)
        {
            _partitionWarning = topicsResult.ErrorMessage ?? "Failed to load topic metadata for hosted partitions.";
            return;
        }

        var topicNames = topicsResult.Value.Items
            .Select(topic => topic.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (topicNames.Length == 0)
            return;

        var detailResults = await Task.WhenAll(topicNames.Select(topicName => AdminClient.GetTopicDetailAsync(topicName)));
        var rows = new List<HostedPartitionRow>();

        foreach (var detailResult in detailResults.Where(result => result.IsSuccess && result.Value is not null))
        {
            foreach (var partition in detailResult.Value!.Partitions)
            {
                var isLeader = string.Equals(partition.LeaderNodeId, NodeId, StringComparison.OrdinalIgnoreCase);
                var isReplica = partition.ReplicaNodeIds.Contains(NodeId, StringComparer.OrdinalIgnoreCase);
                if (!isLeader && !isReplica)
                    continue;

                rows.Add(new HostedPartitionRow
                {
                    TopicName = detailResult.Value.Name,
                    PartitionId = partition.PartitionId,
                    LeaderNodeId = partition.LeaderNodeId,
                    ReplicaNodeIds = partition.ReplicaNodeIds,
                    InSyncReplicaIds = partition.InSyncReplicaIds,
                    MessageCount = partition.MessageCount,
                    IsLeader = isLeader,
                    IsInSync = isLeader || partition.InSyncReplicaIds.Contains(NodeId, StringComparer.OrdinalIgnoreCase),
                });
            }
        }

        var failedTopics = detailResults.Count(result => !result.IsSuccess || result.Value is null);
        if (failedTopics > 0)
            _partitionWarning = $"Hosted partition details could not be loaded for {failedTopics} topic(s).";

        _hostedPartitions = rows
            .OrderBy(row => row.TopicName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.PartitionId)
            .ToList();

        if (_hostedPartitions.Count == 0 && (_node?.AssignedPartitionCount ?? 0) > 0 && string.IsNullOrWhiteSpace(_partitionWarning))
            _partitionWarning = "This node reports assigned partitions, but detailed placement metadata was unavailable from the topic endpoints.";
    }

    private async Task LoadRecentActivityAsync(int page = 1)
    {
        _activityWarning = null;
        _isLoadingActivity = true;

        try
        {
            var filter = BuildActivityFilter();
            var activityTask = AdminClient.GetAuditLogsAsync(filter, page, ActivityPageSize);
            var countTask = AdminClient.GetAuditLogTotalCountAsync(filter);

            await Task.WhenAll(activityTask, countTask);

            var result = await activityTask;

            if (!result.IsSuccess || result.Value is null)
            {
                _recentActivity = [];
                _activityTotalCount = 0;
                _activityWarning = result.ErrorMessage ?? "Recent node activity could not be loaded.";
                return;
            }

            _recentActivity = result.Value
                .OrderByDescending(entry => entry.Timestamp)
                .ToList();
            _activityPage = page;

            var countResult = await countTask;
            _activityTotalCount = countResult.IsSuccess
                ? countResult.Value
                : ((page - 1) * ActivityPageSize) + _recentActivity.Count;
        }
        catch (Exception ex)
        {
            _recentActivity = [];
            _activityTotalCount = 0;
            _activityWarning = ex.Message;
        }
        finally
        {
            _isLoadingActivity = false;
        }
    }

    private Task ApplyActivityFiltersAsync()
        => LoadRecentActivityAsync(1);

    private async Task ResetActivityFiltersAsync()
    {
        _activityFilter.Principal = null;
        _activityFilter.Action = null;
        _activityFilter.Result = null;
        await LoadRecentActivityAsync(1);
    }

    private Task RefreshRecentActivityAsync()
        => LoadRecentActivityAsync(_activityPage);

    private Task LoadNextActivityPageAsync()
        => CanLoadNextActivityPage ? LoadRecentActivityAsync(_activityPage + 1) : Task.CompletedTask;

    private Task LoadPreviousActivityPageAsync()
        => CanLoadPreviousActivityPage ? LoadRecentActivityAsync(_activityPage - 1) : Task.CompletedTask;

    private AuditLogFilter BuildActivityFilter()
        => new()
        {
            Resource = NodeId,
            Principal = NormalizeAuditFilter(_activityFilter.Principal),
            Action = NormalizeAuditFilter(_activityFilter.Action),
            Result = NormalizeAuditFilter(_activityFilter.Result),
        };

    private static string? NormalizeAuditFilter(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string FormatUptime(TimeSpan? uptime)
    {
        if (uptime is null)
            return "—";

        if (uptime.Value.TotalDays >= 1)
            return $"{(int)uptime.Value.TotalDays}d {uptime.Value.Hours}h";

        if (uptime.Value.TotalHours >= 1)
            return $"{(int)uptime.Value.TotalHours}h {uptime.Value.Minutes}m";

        return $"{uptime.Value.Minutes}m {uptime.Value.Seconds}s";
    }

    private static string FormatPercent(double? percent) =>
        percent.HasValue ? $"{percent.Value:F0}%" : "—";

    private static string FormatCount(long? value)
        => value.HasValue ? value.Value.ToString("N0") : "—";

    private static string FormatBytes(long? bytes)
    {
        if (!bytes.HasValue)
            return "—";

        var value = bytes.Value;
        return value switch
        {
            >= 1_073_741_824 => $"{value / 1_073_741_824d:F1} GiB",
            >= 1_048_576 => $"{value / 1_048_576d:F1} MiB",
            >= 1024 => $"{value / 1024d:F1} KiB",
            _ => $"{value:N0} B",
        };
    }

    private static string? GetStoredDataSubTitle(NodeHealthDto? health)
    {
        if (health is null || health.StoredBytes <= 0 || health.DiskCapacityBytes <= 0)
            return null;

        var percent = health.StoredBytes / (double)health.DiskCapacityBytes * 100d;
        return $"{percent:F1}% of capacity";
    }

    private static string? GetDiskFreeSubTitle(NodeHealthDto? health)
    {
        if (health is null || health.DiskCapacityBytes <= 0)
            return null;

        var usedBytes = Math.Max(0, health.DiskCapacityBytes - health.DiskFreeBytes);
        var usedPercent = usedBytes / (double)health.DiskCapacityBytes * 100d;
        return $"{usedPercent:F0}% used";
    }

    private static bool HasAdvancedInlineSettings(BeepStreamConfigFile? config)
        => RemoteNodeConfigEditScope.HasUnmanagedKeys(config, RemoteNodeConfigEditScope.InlineManagedKeys);

    private static string GetInlineEditWarning(BeepStreamConfigFile? config)
        => RemoteNodeConfigEditScope.BuildWarningMessage(
            config,
            RemoteNodeConfigEditScope.InlineManagedKeys,
            "This quick editor only updates storage and cluster seed settings for the selected registered node.");

    private static string[] GetClusterSeeds(BeepStreamConfigFile? config)
        => config?.GetStringList("cluster.seeds") ?? Array.Empty<string>();

    private static string GetStorageLocationSummary(string? storageProvider, BeepStreamConfigFile? config)
        => storageProvider?.ToLowerInvariant() switch
        {
            "file" => config?.GetString("storage.file.data.dir") ?? "Not configured",
            "memory" => "No persisted storage location",
            "sqlite" or "litedb" or "postgres" or "sqlserver" or "redis" => "Configured through the persisted node config",
            _ => "Storage target unavailable",
        };

    private void NavigateToTopic(string topicName)
        => Nav.NavigateTo(NavConstants.TopicDetail(topicName));

    private async Task RestartNode()
    {
        var confirmed = await DialogService.ShowMessageBoxAsync("Restart Node", $"Are you sure you want to restart node '{NodeId}'?", yesText: "Restart", cancelText: "Cancel");
        if (confirmed != true) return;

        _isWorking = true;
        try
        {
            var result = await AdminClient.AdminRestartLiveNodeAsync(NodeId);
            if (result.IsSuccess)
            {
                Snackbar.Add($"Node {NodeId} restart initiated", Severity.Success);
            }
            else
            {
                Snackbar.Add($"Failed to restart node: {result.ErrorMessage}", Severity.Error);
            }
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Error: {ex.Message}", Severity.Error);
        }
        finally
        {
            _isWorking = false;
        }
    }

    private async Task ReassignPartitions()
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Reassign Partitions",
            $"This triggers a cluster-wide rebalance and may move partitions across multiple nodes while targeting node '{NodeId}'. Continue?",
            yesText: "Reassign",
            cancelText: "Cancel");
        if (confirmed != true) return;

        _isWorking = true;
        try
        {
            var result = await AdminClient.AdminReassignNodePartitionsAsync(NodeId);
            if (result.IsSuccess)
            {
                Snackbar.Add($"Partition reassignment completed for node {NodeId}", Severity.Success);
                await LoadHostedPartitionsAsync();
                await LoadRecentActivityAsync();
            }
            else
            {
                Snackbar.Add($"Failed to reassign partitions: {result.ErrorMessage}", Severity.Error);
            }
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Error: {ex.Message}", Severity.Error);
        }
        finally
        {
            _isWorking = false;
        }
    }

    private async Task ConfirmDecommission()
    {
        var confirmed = await DialogService.ShowMessageBoxAsync("Decommission Node", $"This will permanently remove node '{NodeId}'. This cannot be undone.", yesText: "Decommission", cancelText: "Cancel");
        if (confirmed != true) return;

        _isWorking = true;
        try
        {
            var result = await AdminClient.AdminDecommissionLiveNodeAsync(NodeId);
            if (result.IsSuccess)
            {
                Snackbar.Add($"Node {NodeId} decommissioned", Severity.Success);
                Nav.NavigateTo(NavConstants.Nodes);
            }
            else
                Snackbar.Add($"Failed to decommission: {result.ErrorMessage}", Severity.Error);
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Error: {ex.Message}", Severity.Error);
        }
        finally
        {
            _isWorking = false;
        }
    }

    private static Color GetStatusColor(string? status) => status switch
    {
        "Running" or "RUNNING" => Color.Success,
        "Degraded" or "DEGRADED" => Color.Warning,
        _ => Color.Error
    };

    private static Color GetRoleColor(string? role) => role switch
    {
        "ControllerBroker" => Color.Warning,
        "Broker" => Color.Primary,
        _ => Color.Info
    };

    private static Color GetLoadColor(double? percent) => percent switch
    {
        null => Color.Default,
        >= 90 => Color.Error,
        >= 70 => Color.Warning,
        _ => Color.Success
    };

    private static Color GetAuditResultColor(string? result) => result switch
    {
        "Ok" or "Success" => Color.Success,
        "Denied" => Color.Error,
        "Error" => Color.Warning,
        _ => Color.Default,
    };

    private static string GetPartitionHealthLabel(HostedPartitionRow row)
    {
        if (!row.IsLeader && !row.IsInSync)
            return "Out of sync";

        if (row.IsUnderReplicated)
            return "Under-replicated";

        return "Healthy";
    }

    private static Color GetPartitionHealthColor(HostedPartitionRow row)
    {
        if (!row.IsLeader && !row.IsInSync)
            return Color.Error;

        if (row.IsUnderReplicated)
            return Color.Warning;

        return Color.Success;
    }

    private sealed class HostedPartitionRow
    {
        public string TopicName { get; init; } = string.Empty;
        public int PartitionId { get; init; }
        public string LeaderNodeId { get; init; } = string.Empty;
        public IReadOnlyList<string> ReplicaNodeIds { get; init; } = [];
        public IReadOnlyList<string> InSyncReplicaIds { get; init; } = [];
        public long MessageCount { get; init; }
        public bool IsLeader { get; init; }
        public bool IsInSync { get; init; }
        public bool IsUnderReplicated => ReplicaNodeIds.Count > InSyncReplicaIds.Count;
        public string RoleLabel => IsLeader ? "Leader" : "Replica";
    }
}
