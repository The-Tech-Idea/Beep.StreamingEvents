using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public partial class NodeList
{
    [Inject] private IDialogService         DialogService { get; set; } = default!;
    [Inject] private IStreamingAdminClient  AdminClient   { get; set; } = default!;
    [Inject] private ISnackbar              Snackbar      { get; set; } = default!;
    [Inject] private IJSRuntime             JS            { get; set; } = default!;

    private static readonly IReadOnlyList<TableExportColumn<NodeSummaryDto>> _nodeExportColumns =
        NodeColumnRegistry.Columns;

    private IReadOnlyList<NodeSummaryDto> _nodes = Array.Empty<NodeSummaryDto>();
    private string _searchText = string.Empty;
    private string _roleFilter = string.Empty;
    private string _statusFilter = string.Empty;
    private bool _isLoadingNodes;
    private bool _isWorking;
    private bool _isExporting;
    private string? _loadError;
    private string? _workError;

    private NodeSummaryDto? _selectedNode;
    private BeepStreamConfigFile? _selectedNodeConfig;
    private bool _isLoadingNodeConfig;
    private string? _nodeConfigError;

    // Inline-edit state
    private bool   _isEditing;
    private bool   _isSaving;
    private string? _saveError;
    private string  _editProvider         = "memory";
    private string  _editStorageValue     = string.Empty;
    private List<string> _editSeeds       = new();
    private string  _editNewSeed          = string.Empty;
    private int     _editReplicationFactor = 1;

    private bool EditUsesDataDirectory    => _editProvider == "file";
    private bool EditUsesConnectionString => _editProvider is "sqlite" or "litedb" or "postgres" or "sqlserver" or "redis";
    private IReadOnlyList<NodeSummaryDto> FilteredNodes => _nodes
        .Where(MatchesFilters)
        .OrderBy(node => node.NodeId, StringComparer.OrdinalIgnoreCase)
        .ToList();
    private IReadOnlyList<string> AvailableRoles => _nodes
        .Select(node => node.Role)
        .Where(role => !string.IsNullOrWhiteSpace(role))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(role => role, StringComparer.OrdinalIgnoreCase)
        .ToList();
    private IReadOnlyList<string> AvailableStatuses => _nodes
        .Select(node => node.Status)
        .Where(status => !string.IsNullOrWhiteSpace(status))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(status => status, StringComparer.OrdinalIgnoreCase)
        .ToList();
    private int HealthyNodeCount => FilteredNodes.Count(node => string.Equals(node.Status, "Running", StringComparison.OrdinalIgnoreCase));
    private int ControllerNodeCount => FilteredNodes.Count(node => string.Equals(node.Role, "ControllerBroker", StringComparison.OrdinalIgnoreCase));
    private int AssignedPartitionTotal => FilteredNodes.Sum(node => node.AssignedPartitionCount);
    private string NodesEmptyStateMessage => _nodes.Count == 0
        ? "No registered nodes found. Use Discover Nodes for localhost/network scans or Add Node for a manual entry. The local ApiService runtime is configured separately on the Local Runtime page."
        : "No registered nodes match the current filters.";

    protected override Task OnInitializedAsync()
        => LoadNodesAsync();

    private async Task OpenRegisterNodeDialog()
    {
        var dialog = await DialogService.ShowAsync<NodeWizard>("Add Node",
            new DialogOptions { MaxWidth = MaxWidth.Large, FullWidth = true, CloseButton = true });
        var result = await dialog.Result;
        if (result is not null && !result.Canceled)
            await LoadNodesAsync();
    }

    private async Task OpenEditNodeDialog(NodeSummaryDto node)
    {
        var parameters = new DialogParameters
        {
            [nameof(RegisterNodeDialog.ExistingNode)] = node,
        };

        var dialog = await DialogService.ShowAsync<RegisterNodeDialog>(
            "Update Node",
            parameters,
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true });

        var result = await dialog.Result;
        if (result is not null && !result.Canceled)
        {
            await LoadNodesAsync();
            await ReloadSelectionAsync(node.NodeId, fallback: node);
        }
    }

    private async Task OpenDiscoverNodesDialog()
    {
        var dialog = await DialogService.ShowAsync<DiscoverNodesDialog>(
            "Discover Nodes",
            new DialogOptions { MaxWidth = MaxWidth.Large, FullWidth = true });

        var result = await dialog.Result;
        if (result is not null && !result.Canceled)
            await LoadNodesAsync();
    }

    private Task PromoteToLeader(string nodeId)
        => SetNodeRoleAsync(nodeId, "ControllerBroker");

    private Task DemoteToBroker(string nodeId)
        => SetNodeRoleAsync(nodeId, "Broker");

    private Task SetObserver(string nodeId)
        => SetNodeRoleAsync(nodeId, "Observer");

    private async Task LoadNodesAsync()
    {
        _isLoadingNodes = true;
        _loadError = null;
        _workError = null;

        try
        {
            var result = await AdminClient.GetNodesAsync();
            if (!result.IsSuccess || result.Value is null)
            {
                _nodes = Array.Empty<NodeSummaryDto>();
                _loadError = result.ErrorMessage ?? "Failed to load nodes.";
                return;
            }

            _nodes = result.Value;

            if (_selectedNode is not null)
            {
                var refreshed = _nodes.FirstOrDefault(n => n.NodeId == _selectedNode.NodeId);
                if (refreshed is null)
                    ClearNodeDetails();
                else
                    _selectedNode = refreshed;
            }
        }
        finally
        {
            _isLoadingNodes = false;
        }
    }

    private void ClearWorkError() => _workError = null;

    private async Task SetNodeRoleAsync(string nodeId, string role)
    {
        _workError = null;
        _isWorking = true;

        try
        {
            var result = await AdminClient.AdminSetNodeRoleAsync(nodeId, role);
            if (!result.IsSuccess)
            {
                _workError = result.ErrorMessage ?? "Failed to update node role.";
                return;
            }

            await LoadNodesAsync();
            await ReloadSelectionAsync(nodeId);
        }
        finally
        {
            _isWorking = false;
        }
    }

    private async Task ShowNodeDetails(NodeSummaryDto node)
    {
        _selectedNode = node;
        _selectedNodeConfig = null;
        _nodeConfigError = null;
        _isLoadingNodeConfig = true;
        _isEditing = false;
        _saveError = null;

        await InvokeAsync(StateHasChanged);

        try
        {
            var result = await AdminClient.AdminGetNodeConfigAsync(node.NodeId);
            if (result.IsSuccess)
                _selectedNodeConfig = result.Value;
            else
                _nodeConfigError = result.ErrorMessage ?? "Failed to load persisted node config.";
        }
        finally
        {
            _isLoadingNodeConfig = false;
        }
    }

    private void ClearNodeDetails()
    {
        _selectedNode = null;
        _selectedNodeConfig = null;
        _nodeConfigError = null;
        _isLoadingNodeConfig = false;
        _isEditing = false;
        _isSaving = false;
        _saveError = null;
    }

    private void StartEditDetails()
    {
        if (_selectedNodeConfig is null) return;

        var config = _selectedNodeConfig;
        _editProvider = (config.GetString("storage.provider", "memory") ?? "memory").Trim().ToLowerInvariant();
        _editReplicationFactor = config.GetInt("cluster.replication.factor", 1);
        _editSeeds = new List<string>(config.GetStringList("cluster.seeds"));
        _editStorageValue = _editProvider switch
        {
            "file"      => config.GetString("storage.file.data.dir",               "./beep-data") ?? "./beep-data",
            "sqlite"    => config.GetString("storage.sqlite.connection.string",    string.Empty) ?? string.Empty,
            "litedb"    => config.GetString("storage.litedb.connection.string",    string.Empty) ?? string.Empty,
            "postgres"  => config.GetString("storage.postgres.connection.string",  string.Empty) ?? string.Empty,
            "sqlserver" => config.GetString("storage.sqlserver.connection.string", string.Empty) ?? string.Empty,
            "redis"     => config.GetString("storage.redis.connection.string",     string.Empty) ?? string.Empty,
            _           => string.Empty,
        };
        _saveError  = null;
        _isEditing  = true;
    }

    private void CancelEdit()
    {
        _isEditing = false;
        _saveError = null;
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

    private async Task SaveNodeConfig()
    {
        var node = _selectedNode;
        if (node is null) return;

        _saveError = null;
        _isSaving  = true;
        StateHasChanged();

        try
        {
            var updatedConfig = BuildEditedConfig(node.NodeId);
            var saveResult = await AdminClient.AdminSaveNodeConfigAsync(node.NodeId, updatedConfig);

            if (!saveResult.IsSuccess)
            {
                _saveError = saveResult.ErrorMessage ?? "Failed to save node configuration.";
                return;
            }

            _selectedNodeConfig = updatedConfig;
            var updatedNode = node with
            {
                StorageProvider = _editProvider,
                ClusterSeedCount = _editSeeds.Count,
                ReplicationFactor = _editSeeds.Count == 0 ? 1 : _editReplicationFactor,
            };

            _isEditing = false;
            await LoadNodesAsync();
            await ReloadSelectionAsync(node.NodeId, fallback: updatedNode);
        }
        finally
        {
            _isSaving = false;
        }
    }

    private BeepStreamConfigFile BuildEditedConfig(string nodeId)
    {
        var config = _selectedNodeConfig?.Clone() ?? new BeepStreamConfigFile();
        config.SetNormalized("nodeId", nodeId);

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

    private async Task ConfirmRemove(string nodeId)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Remove Node",
            $"Remove node '{nodeId}' from the cluster? This action cannot be undone.",
            yesText: "Remove", cancelText: "Cancel");

        if (confirmed == true)
            await RemoveNodeAsync(nodeId);
    }

    private async Task RemoveNodeAsync(string nodeId)
    {
        _workError = null;
        _isWorking = true;

        try
        {
            var result = await AdminClient.AdminDecommissionLiveNodeAsync(nodeId);
            if (!result.IsSuccess)
            {
                _workError = result.ErrorMessage ?? "Failed to remove node.";
                return;
            }

            if (_selectedNode?.NodeId == nodeId)
                ClearNodeDetails();

            await LoadNodesAsync();
        }
        finally
        {
            _isWorking = false;
        }
    }

    private async Task ReloadSelectionAsync(string nodeId, NodeSummaryDto? fallback = null)
    {
        if (_selectedNode?.NodeId != nodeId && fallback is null)
            return;

        var node = _nodes.FirstOrDefault(n => n.NodeId == nodeId) ?? fallback;
        if (node is null)
        {
            ClearNodeDetails();
            return;
        }

        await ShowNodeDetails(node);
    }

    private Task ExportNodesCsvAsync()
        => ExportNodesAsync(
            "csv",
            "text/csv;charset=utf-8",
            nodes => TableExportHelpers.ToCsv(nodes, _nodeExportColumns),
            count => $"Exported {count} filtered node record(s) as CSV.");

    private Task ExportNodesJsonAsync()
        => ExportNodesAsync(
            "json",
            "application/json;charset=utf-8",
            nodes => TableExportHelpers.ToJson(nodes, _nodeExportColumns),
            count => $"Exported {count} filtered node record(s) as JSON.");

    private async Task ExportNodesAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<NodeSummaryDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var nodes = FilteredNodes;
        if (nodes.Count == 0)
            return;

        _isExporting = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(nodes);
            var fileName = TableExportHelpers.BuildFileName("cluster-nodes", extension);

            await JS.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, contentType).ConfigureAwait(false);
            Snackbar.Add(successMessageFactory(nodes.Count), Severity.Success);
        }
        catch (InvalidOperationException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException ex)
        {
            Snackbar.Add(ex.Message, Severity.Error);
        }
        finally
        {
            _isExporting = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private static string FormatUptime(TimeSpan? uptime)
    {
        if (uptime is null) return "—";
        if (uptime.Value.TotalDays >= 1)
            return $"{(int)uptime.Value.TotalDays}d {uptime.Value.Hours}h";
        if (uptime.Value.TotalHours >= 1)
            return $"{(int)uptime.Value.TotalHours}h {uptime.Value.Minutes}m";
        return $"{(int)uptime.Value.TotalMinutes}m";
    }

    private static Color GetRoleColor(string role) => role switch
    {
        "ControllerBroker" => Color.Primary,
        "Broker"           => Color.Info,
        "Observer"         => Color.Default,
        _                  => Color.Default
    };

    private static Color GetStatusColor(string status) => status switch
    {
        "Running"  => Color.Success,
        "Degraded" => Color.Warning,
        "Offline"  => Color.Error,
        _          => Color.Default
    };

    private static string FormatStorageProvider(string? provider)
        => string.IsNullOrWhiteSpace(provider) ? "Memory" : provider.Trim();

    private static string GetClusterTopologySummary(NodeSummaryDto node)
        => node.ClusterSeedCount > 0
            ? $"{node.ClusterSeedCount} seed(s) / RF {Math.Max(1, node.ReplicationFactor)}"
            : "Standalone";

    private static string GetRoleGuidance(string role) => role switch
    {
        "ControllerBroker" => "This node is the single control-plane leader and can also host partitions.",
        "Observer" => "This node stays attached for passive, monitoring, or replay-oriented workloads.",
        _ => "This node handles normal data-plane traffic and partition hosting.",
    };

    private static bool HasAdvancedInlineSettings(BeepStreamConfigFile? config)
        => RemoteNodeConfigEditScope.HasUnmanagedKeys(config, RemoteNodeConfigEditScope.InlineManagedKeys);

    private static string GetInlineEditWarning(BeepStreamConfigFile? config)
        => RemoteNodeConfigEditScope.BuildWarningMessage(
            config,
            RemoteNodeConfigEditScope.InlineManagedKeys,
            "This quick editor only updates storage and cluster seed settings for the selected registered node.");

    private static string[] GetClusterSeeds(BeepStreamConfigFile? config)
        => config?.GetStringList("cluster.seeds") ?? Array.Empty<string>();

    private static IEnumerable<KeyValuePair<string, string>> GetConfigProperties(BeepStreamConfigFile? config)
        => config is null
            ? Array.Empty<KeyValuePair<string, string>>()
            : config.Properties.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase);

    private static string GetStorageDetail(BeepStreamConfigFile? config)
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

    private bool MatchesFilters(NodeSummaryDto node)
    {
        if (!string.IsNullOrWhiteSpace(_roleFilter)
            && !string.Equals(node.Role, _roleFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(_statusFilter)
            && !string.Equals(node.Status, _statusFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_searchText))
            return true;

        return Contains(node.NodeId, _searchText)
            || Contains(node.ClusterId, _searchText)
            || Contains(node.Role, _searchText)
            || Contains(node.Status, _searchText)
            || Contains(node.Host, _searchText)
            || Contains(node.Url, _searchText)
            || Contains(node.Label, _searchText)
            || Contains(node.StorageProvider, _searchText)
            || node.Port.ToString().Contains(_searchText, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);
}
