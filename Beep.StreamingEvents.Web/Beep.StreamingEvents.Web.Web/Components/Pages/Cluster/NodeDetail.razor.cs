using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Cluster;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public sealed partial class NodeDetail
{
    [Parameter] public string NodeId { get; set; } = string.Empty;
    [SupplyParameterFromQuery(Name = "cluster")] public string? ClusterId { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IClusterNodeDomainService NodeDomainService { get; set; } = default!;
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
    private List<ClusterHostedPartitionRow> _hostedPartitions = [];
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
    private string StorageLocationSummary => NodeDomainService.GetStorageLocationSummary(_node?.StorageProvider, _config);
    private string LastHealthSampleLabel => _nodeHealth is null ? "—" : _nodeHealth.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
    private string RecentActivitySummary => _activityTotalCount switch
    {
        0 => HasActivityFilters
            ? "No node activity matches the current filters."
            : "No recent node activity has been recorded for this node yet.",
        1 => "1 matching activity entry",
        _ => $"{_activityTotalCount:N0} matching activity entries",
    };
    private string NodesRoute => NavConstants.NodesForCluster(ClusterId);

    protected override async Task OnParametersSetAsync()
    {
        if (string.Equals(_loadedNodeId, NodeId, StringComparison.Ordinal))
            return;

        _loadedNodeId = NodeId;
        _breadcrumbs = BreadcrumbFactory.NodeDetail(NodeId, ClusterId);
        await LoadNodeAsync().ConfigureAwait(false);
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
            var nodesResult = await AdminClient.GetNodesAsync().ConfigureAwait(false);
            if (nodesResult.IsSuccess && nodesResult.Value is not null)
                _node = nodesResult.Value.FirstOrDefault(n => n.NodeId == NodeId);

            if (_node is null)
            {
                _error = $"Node '{NodeId}' was not found.";
                return;
            }

            var configResult = await AdminClient.AdminGetNodeConfigAsync(NodeId).ConfigureAwait(false);
            if (configResult.IsSuccess && configResult.Value is not null)
                _config = configResult.Value;

            var nodeHealthResult = await AdminClient.GetNodeHealthAsync().ConfigureAwait(false);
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

            await LoadHostedPartitionsAsync().ConfigureAwait(false);
            await LoadRecentActivityAsync().ConfigureAwait(false);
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
        var editState = NodeDomainService.CreateEditState(config, _node?.StorageProvider, _node?.ReplicationFactor ?? 1);

        _editProvider = editState.Provider;
        _editReplicationFactor = editState.ReplicationFactor;
        _editSeeds = editState.Seeds.ToList();
        _editStorageValue = editState.StorageValue;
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
            var saveResult = await AdminClient.AdminSaveNodeConfigAsync(NodeId, updatedConfig).ConfigureAwait(false);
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
        => NodeDomainService.BuildEditedConfig(
            _config,
            NodeId,
            new ClusterNodeEditState(_editProvider, _editStorageValue, _editSeeds, _editReplicationFactor));

    private async Task LoadHostedPartitionsAsync()
    {
        var result = await NodeDomainService.LoadHostedPartitionsAsync(NodeId, _node?.AssignedPartitionCount ?? 0).ConfigureAwait(false);
        _hostedPartitions = result.Rows.ToList();
        _partitionWarning = result.Warning;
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

            await Task.WhenAll(activityTask, countTask).ConfigureAwait(false);

            var result = await activityTask.ConfigureAwait(false);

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

            var countResult = await countTask.ConfigureAwait(false);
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
        await LoadRecentActivityAsync(1).ConfigureAwait(false);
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

    private string FormatUptime(TimeSpan? uptime)
        => NodeDomainService.FormatUptime(uptime, includeSecondsForShortDuration: true);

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

    private string GetInlineEditWarning(BeepStreamConfigFile? config)
        => NodeDomainService.GetInlineEditWarning(config);

    private string[] GetClusterSeeds(BeepStreamConfigFile? config)
        => NodeDomainService.GetClusterSeeds(config);

    private void NavigateToTopic(string topicName)
        => Nav.NavigateTo(NavConstants.TopicDetail(topicName));

    private async Task RestartNode()
    {
        var confirmed = await DialogService.ShowMessageBoxAsync("Restart Node", $"Are you sure you want to restart node '{NodeId}'?", yesText: "Restart", cancelText: "Cancel").ConfigureAwait(false);
        if (confirmed != true) return;

        _isWorking = true;
        try
        {
            var result = await AdminClient.AdminRestartLiveNodeAsync(NodeId).ConfigureAwait(false);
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
            cancelText: "Cancel").ConfigureAwait(false);
        if (confirmed != true) return;

        _isWorking = true;
        try
        {
            var result = await AdminClient.AdminReassignNodePartitionsAsync(NodeId).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                Snackbar.Add($"Partition reassignment completed for node {NodeId}", Severity.Success);
                await LoadHostedPartitionsAsync().ConfigureAwait(false);
                await LoadRecentActivityAsync().ConfigureAwait(false);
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
        var confirmed = await DialogService.ShowMessageBoxAsync("Decommission Node", $"This will permanently remove node '{NodeId}'. This cannot be undone.", yesText: "Decommission", cancelText: "Cancel").ConfigureAwait(false);
        if (confirmed != true) return;

        _isWorking = true;
        try
        {
            var result = await AdminClient.AdminDecommissionLiveNodeAsync(NodeId).ConfigureAwait(false);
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

    private Color GetStatusColor(string? status)
        => NodeDomainService.GetStatusColor(status);

    private Color GetRoleColor(string? role)
        => NodeDomainService.GetRoleColor(role);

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

    private string GetPartitionHealthLabel(ClusterHostedPartitionRow row)
        => NodeDomainService.GetPartitionHealthLabel(row);

    private Color GetPartitionHealthColor(ClusterHostedPartitionRow row)
        => NodeDomainService.GetPartitionHealthColor(row);
}
