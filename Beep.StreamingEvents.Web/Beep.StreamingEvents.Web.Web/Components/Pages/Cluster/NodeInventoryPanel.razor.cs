using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Cluster;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public sealed partial class NodeInventoryPanel : ComponentBase, IAsyncDisposable
{
    [Parameter] public string? ClusterId { get; set; }
    [Parameter] public bool ShowHeading { get; set; } = true;
    [Parameter] public bool ShowInfoAlert { get; set; } = true;

    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IClusterNodeDomainService NodeDomainService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private static readonly IReadOnlyList<TableExportColumn<NodeSummaryDto>> _nodeExportColumns =
        NodeColumnRegistry.Columns;

    // Disposed via IAsyncDisposable to cancel any in-flight API call when the circuit
    // navigates away before a response arrives.
    private CancellationTokenSource _cts = new();

    // Tracks the ClusterId value that was active the last time we called the API so that
    // OnParametersSetAsync can short-circuit when the parent re-renders without changing
    // the cluster scope.
    private string? _lastClusterId = "\0"; // sentinel: guaranteed ≠ any real id or null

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

    private bool _isEditing;
    private bool _isSaving;
    private string? _saveError;
    private string _editProvider = "memory";
    private string _editStorageValue = string.Empty;
    private List<string> _editSeeds = new();
    private string _editNewSeed = string.Empty;
    private int _editReplicationFactor = 1;

    private bool EditUsesDataDirectory => _editProvider == "file";
    private bool EditUsesConnectionString => _editProvider is "sqlite" or "litedb" or "postgres" or "sqlserver" or "redis";

    // ScopedNodes and FilteredNodes are lightweight computed properties; they are backed by
    // _nodes (a materialized IReadOnlyList) so re-evaluation on each render is cheap.
    private IReadOnlyList<NodeSummaryDto> ScopedNodes => FilterNodesForCluster(_nodes, ClusterId);
    private IReadOnlyList<NodeSummaryDto> FilteredNodes => ScopedNodes
        .Where(MatchesFilters)
        .OrderBy(n => n.NodeId, StringComparer.OrdinalIgnoreCase)
        .ToList();
    private IReadOnlyList<string> AvailableRoles => ScopedNodes
        .Select(n => n.Role)
        .Where(r => !string.IsNullOrWhiteSpace(r))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(r => r, StringComparer.OrdinalIgnoreCase)
        .ToList();
    private IReadOnlyList<string> AvailableStatuses => ScopedNodes
        .Select(n => n.Status)
        .Where(s => !string.IsNullOrWhiteSpace(s))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
        .ToList();

    // Header stats reflect the full cluster picture regardless of the active filter.
    // The filter area separately shows how many rows currently pass the search/role/status filter.
    private int TotalNodeCount => ScopedNodes.Count;
    private int HealthyNodeCount => ScopedNodes.Count(n => string.Equals(n.Status, "Running", StringComparison.OrdinalIgnoreCase));
    private int ControllerNodeCount => ScopedNodes.Count(n => string.Equals(n.Role, "ControllerBroker", StringComparison.OrdinalIgnoreCase));
    private int AssignedPartitionTotal => ScopedNodes.Sum(n => n.AssignedPartitionCount);

    private string HeadingDescription => string.IsNullOrWhiteSpace(ClusterId)
        ? "Manage registered cluster members and inspect their role and health."
        : $"Manage registered members for cluster '{ClusterId}' and inspect their role and health.";
    private string InfoBannerText => string.IsNullOrWhiteSpace(ClusterId)
        ? "Registered node records for remote or external cluster members. The local ApiService runtime config lives on the Local Runtime page. ControllerBroker is the control-plane leader and may also host partitions. Broker nodes handle normal data-plane work. Observer nodes stay attached for passive or monitoring workloads."
        : $"Registered node records scoped to cluster '{ClusterId}'. ControllerBroker is the control-plane leader and may also host partitions. Broker nodes handle normal data-plane work. Observer nodes stay attached for passive or monitoring workloads.";
    private string NodesEmptyStateMessage => ScopedNodes.Count == 0
        ? string.IsNullOrWhiteSpace(ClusterId)
            ? "No registered nodes found. Use Discover Nodes for localhost or network scans, or Add Node for a manual entry."
            : $"No registered nodes were found for cluster '{ClusterId}'. Use Discover Nodes or Add Node to register one."
        : "No registered nodes match the current filters.";

    protected override async Task OnParametersSetAsync()
    {
        // Guard: only reload from the API when ClusterId actually changes. Without this,
        // every parent re-render (e.g. SignalR updates on ClusterDetailPage) triggers an
        // unnecessary network call.
        if (string.Equals(_lastClusterId, ClusterId, StringComparison.Ordinal))
            return;

        _lastClusterId = ClusterId;

        // Drop any stale selection from the previous cluster scope before the new data arrives.
        if (_selectedNode is not null && !MatchesClusterFilter(_selectedNode))
            ClearNodeDetails();

        await LoadNodesAsync().ConfigureAwait(false);
    }

    private async Task OpenRegisterNodeDialog()
    {
        var dialog = await DialogService.ShowAsync<NodeWizard>("Add Node",
            new DialogOptions { MaxWidth = MaxWidth.Large, FullWidth = true, CloseButton = true }).ConfigureAwait(false);
        var result = await dialog.Result.ConfigureAwait(false);
        if (result is not null && !result.Canceled)
            await LoadNodesAsync().ConfigureAwait(false);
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
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true }).ConfigureAwait(false);

        var result = await dialog.Result.ConfigureAwait(false);
        if (result is not null && !result.Canceled)
        {
            await LoadNodesAsync().ConfigureAwait(false);
            await ReloadSelectionAsync(node.NodeId, fallback: node).ConfigureAwait(false);
        }
    }

    private async Task OpenDiscoverNodesDialog()
    {
        var dialog = await DialogService.ShowAsync<DiscoverNodesDialog>(
            "Discover Nodes",
            new DialogOptions { MaxWidth = MaxWidth.Large, FullWidth = true }).ConfigureAwait(false);

        var result = await dialog.Result.ConfigureAwait(false);
        if (result is not null && !result.Canceled)
            await LoadNodesAsync().ConfigureAwait(false);
    }

    private Task PromoteToLeader(string nodeId)
        => SetNodeRoleAsync(nodeId, "ControllerBroker");

    private Task DemoteToBroker(string nodeId)
        => SetNodeRoleAsync(nodeId, "Broker");

    private Task SetObserver(string nodeId)
        => SetNodeRoleAsync(nodeId, "Observer");

    private async Task LoadNodesAsync()
    {
        if (_cts.IsCancellationRequested)
            return;

        _isLoadingNodes = true;
        _loadError = null;
        // Do not touch _workError here. It holds a user-facing message from a previous action
        // (e.g. a failed role change). A background reload should not silently dismiss it.

        try
        {
            var result = await AdminClient.GetNodesAsync().ConfigureAwait(false);

            if (_cts.IsCancellationRequested)
                return;

            if (!result.IsSuccess || result.Value is null)
            {
                _nodes = Array.Empty<NodeSummaryDto>();
                _loadError = result.ErrorMessage ?? "Failed to load nodes.";
                return;
            }

            _nodes = result.Value;

            // Keep the selection in sync: clear it if the selected node is no longer in scope.
            if (_selectedNode is not null)
            {
                var refreshed = _nodes.FirstOrDefault(n => n.NodeId == _selectedNode.NodeId);
                if (refreshed is null || !MatchesClusterFilter(refreshed))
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

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        _cts.Dispose();
    }

    private void ClearWorkError() => _workError = null;

    private async Task SetNodeRoleAsync(string nodeId, string role)
    {
        _workError = null;
        _isWorking = true;

        try
        {
            var result = await AdminClient.AdminSetNodeRoleAsync(nodeId, role).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _workError = result.ErrorMessage ?? "Failed to update node role.";
                return;
            }

            await LoadNodesAsync().ConfigureAwait(false);
            await ReloadSelectionAsync(nodeId).ConfigureAwait(false);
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

        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var result = await AdminClient.AdminGetNodeConfigAsync(node.NodeId).ConfigureAwait(false);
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

        var editState = NodeDomainService.CreateEditState(_selectedNodeConfig, _selectedNode?.StorageProvider, _selectedNode?.ReplicationFactor ?? 1);
        _editProvider = editState.Provider;
        _editReplicationFactor = editState.ReplicationFactor;
        _editSeeds = editState.Seeds.ToList();
        _editStorageValue = editState.StorageValue;
        _saveError = null;
        _isEditing = true;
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
        _isSaving = true;
        StateHasChanged();

        try
        {
            var updatedConfig = BuildEditedConfig(node.NodeId);
            var saveResult = await AdminClient.AdminSaveNodeConfigAsync(node.NodeId, updatedConfig).ConfigureAwait(false);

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
            await LoadNodesAsync().ConfigureAwait(false);
            await ReloadSelectionAsync(node.NodeId, fallback: updatedNode).ConfigureAwait(false);
        }
        finally
        {
            _isSaving = false;
        }
    }

    private BeepStreamConfigFile BuildEditedConfig(string nodeId)
        => NodeDomainService.BuildEditedConfig(
            _selectedNodeConfig,
            nodeId,
            new ClusterNodeEditState(_editProvider, _editStorageValue, _editSeeds, _editReplicationFactor));

    private async Task ConfirmRemove(string nodeId)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Remove Node",
            $"Remove node '{nodeId}' from the cluster? This action cannot be undone.",
            yesText: "Remove", cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed == true)
            await RemoveNodeAsync(nodeId).ConfigureAwait(false);
    }

    private async Task RemoveNodeAsync(string nodeId)
    {
        _workError = null;
        _isWorking = true;

        try
        {
            var result = await AdminClient.AdminDecommissionLiveNodeAsync(nodeId).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _workError = result.ErrorMessage ?? "Failed to remove node.";
                return;
            }

            if (_selectedNode?.NodeId == nodeId)
                ClearNodeDetails();

            await LoadNodesAsync().ConfigureAwait(false);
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
        if (node is null || !MatchesClusterFilter(node))
        {
            ClearNodeDetails();
            return;
        }

        await ShowNodeDetails(node).ConfigureAwait(false);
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

    private string FormatUptime(TimeSpan? uptime)
        => NodeDomainService.FormatUptime(uptime);

    private Color GetRoleColor(string role)
        => NodeDomainService.GetRoleColor(role);

    private Color GetStatusColor(string status)
        => NodeDomainService.GetStatusColor(status);

    private string FormatStorageProvider(string? provider)
        => NodeDomainService.FormatStorageProvider(provider);

    private string GetClusterTopologySummary(NodeSummaryDto node)
        => NodeDomainService.GetClusterTopologySummary(node);

    private string GetRoleGuidance(string role)
        => NodeDomainService.GetRoleGuidance(role);

    private static bool HasAdvancedInlineSettings(BeepStreamConfigFile? config)
        => RemoteNodeConfigEditScope.HasUnmanagedKeys(config, RemoteNodeConfigEditScope.InlineManagedKeys);

    private string GetInlineEditWarning(BeepStreamConfigFile? config)
        => NodeDomainService.GetInlineEditWarning(config);

    private string[] GetClusterSeeds(BeepStreamConfigFile? config)
        => NodeDomainService.GetClusterSeeds(config);

    private static IEnumerable<KeyValuePair<string, string>> GetConfigProperties(BeepStreamConfigFile? config)
        => config is null
            ? Array.Empty<KeyValuePair<string, string>>()
            : config.Properties.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase);

    private string GetStorageDetail(BeepStreamConfigFile? config)
        => NodeDomainService.GetStorageDetail(config);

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

    private bool MatchesClusterFilter(NodeSummaryDto node)
        => string.IsNullOrWhiteSpace(ClusterId)
            || string.Equals(node.ClusterId, ClusterId, StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<NodeSummaryDto> FilterNodesForCluster(IReadOnlyList<NodeSummaryDto> nodes, string? clusterId)
    {
        if (nodes.Count == 0 || string.IsNullOrWhiteSpace(clusterId))
        {
            return nodes;
        }

        return nodes
            .Where(node => string.Equals(node.ClusterId, clusterId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(node => node.NodeId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);
}