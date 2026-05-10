using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.GeoReplication;

public partial class GeoReplicationPage
{
    private static readonly IReadOnlyList<TableExportColumn<RemoteClusterDto>> _clusterExportColumns =
        GeoReplicationColumnRegistry.ClusterColumns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.GeoReplication();

    private static readonly IReadOnlyList<TableExportColumn<ReplicationPolicyDto>> _policyExportColumns =
        GeoReplicationColumnRegistry.PolicyColumns;

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private bool _isLoading;
    private bool _isExportingClusters;
    private bool _isExportingPolicies;
    private string? _error;
    private IReadOnlyList<RemoteClusterDto> _clusters = [];
    private IReadOnlyList<ReplicationPolicyDto> _policies = [];
    private ReplicationStatusDto? _selectedPolicyStatus;
    private string _clusterSearchText = string.Empty;
    private string _clusterHealthFilter = string.Empty;
    private string _policySearchText = string.Empty;
    private string _policyStatusFilter = string.Empty;

    private IReadOnlyList<RemoteClusterDto> FilteredClusters => _clusters
        .Where(MatchesClusterFilters)
        .ToList();

    private IReadOnlyList<ReplicationPolicyDto> FilteredPolicies => _policies
        .Where(MatchesPolicyFilters)
        .ToList();

    private int HealthyClusterCount => _clusters.Count(cluster => string.Equals(cluster.HealthState, "Healthy", StringComparison.OrdinalIgnoreCase));
    private int RunningPolicyCount => _policies.Count(policy => policy.IsRunning);

    private IReadOnlyList<string> AvailableClusterHealthStates => _clusters
        .Select(cluster => cluster.HealthState)
        .Where(state => !string.IsNullOrWhiteSpace(state))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(state => state, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private IReadOnlyList<string> AvailablePolicyStatuses => _policies
        .Select(GetPolicyStatusLabel)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(state => state, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private string ClusterEmptyStateMessage => _clusters.Count == 0
        ? "No remote clusters registered."
        : "No remote clusters match the current filters.";

    private string PolicyEmptyStateMessage => _policies.Count == 0
        ? "No replication policies configured."
        : "No replication policies match the current filters.";

    protected override async Task OnInitializedAsync()
    {
        await ReloadAsync().ConfigureAwait(false);
    }

    private async Task ReloadAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var clustersTask = AdminClient.ListRemoteClustersAsync();
            var policiesTask = AdminClient.ListReplicationPoliciesAsync();

            await Task.WhenAll(clustersTask, policiesTask).ConfigureAwait(false);

            var clustersResult = await clustersTask.ConfigureAwait(false);
            if (!clustersResult.IsSuccess || clustersResult.Value is null)
            {
                _clusters = [];
                _error = clustersResult.ErrorMessage ?? "Failed to load remote clusters";
            }
            else
            {
                _clusters = clustersResult.Value;
            }

            var policiesResult = await policiesTask.ConfigureAwait(false);
            if (!policiesResult.IsSuccess || policiesResult.Value is null)
            {
                _policies = [];
                _error ??= policiesResult.ErrorMessage ?? "Failed to load replication policies";
            }
            else
            {
                _policies = policiesResult.Value;
            }
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task OpenRegisterClusterDialog()
    {
        var dialog = await DialogService.ShowAsync<RegisterClusterDialog>("Register Remote Cluster",
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true }).ConfigureAwait(false);
        var result = await dialog.Result.ConfigureAwait(false);
        if (result is not null && !result.Canceled)
        {
            Snackbar.Add("Remote cluster registered.", Severity.Success);
            await ReloadAsync().ConfigureAwait(false);
        }
    }

    private async Task OpenCreatePolicyDialog()
    {
        var dialog = await DialogService.ShowAsync<CreatePolicyDialog>("Create Replication Policy",
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true }).ConfigureAwait(false);
        var result = await dialog.Result.ConfigureAwait(false);
        if (result is not null && !result.Canceled)
        {
            Snackbar.Add("Replication policy created.", Severity.Success);
            await ReloadAsync().ConfigureAwait(false);
        }
    }

    private async Task RemoveCluster(string clusterId)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Remove Remote Cluster",
            $"Remove remote cluster '{clusterId}'? Replication policies that depend on it may stop working.",
            yesText: "Remove",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed != true)
            return;

        var result = await AdminClient.RemoveClusterAsync(clusterId).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to remove remote cluster";
            return;
        }

        Snackbar.Add("Remote cluster removed.", Severity.Warning);
        await ReloadAsync().ConfigureAwait(false);
    }

    private async Task ViewStatus(string policyName)
    {
        var result = await AdminClient.GetReplicationStatusAsync(policyName).ConfigureAwait(false);
        if (!result.IsSuccess || result.Value is null)
        {
            _selectedPolicyStatus = null;
            _error = result.ErrorMessage ?? "Failed to load replication status";
            return;
        }

        _selectedPolicyStatus = result.Value;
    }

    private async Task PausePolicy(string policyName)
    {
        var result = await AdminClient.PauseReplicationAsync(policyName).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to pause replication policy";
            return;
        }

        Snackbar.Add("Replication policy paused.", Severity.Info);
        await ReloadAsync().ConfigureAwait(false);
    }

    private async Task ResumePolicy(string policyName)
    {
        var result = await AdminClient.ResumeReplicationAsync(policyName).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to resume replication policy";
            return;
        }

        Snackbar.Add("Replication policy resumed.", Severity.Success);
        await ReloadAsync().ConfigureAwait(false);
    }

    private async Task DeletePolicy(string policyName)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Replication Policy",
            $"Delete replication policy '{policyName}'? This cannot be undone.",
            yesText: "Delete",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed != true)
            return;

        var result = await AdminClient.DeleteReplicationPolicyAsync(policyName).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to delete replication policy";
            return;
        }

        if (_selectedPolicyStatus?.PolicyName == policyName)
            _selectedPolicyStatus = null;

        Snackbar.Add("Replication policy deleted.", Severity.Warning);
        await ReloadAsync().ConfigureAwait(false);
    }

    private Task ExportClustersCsvAsync()
        => ExportClustersAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _clusterExportColumns),
            count => $"Exported {count} filtered remote cluster(s) as CSV.");

    private Task ExportClustersJsonAsync()
        => ExportClustersAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _clusterExportColumns),
            count => $"Exported {count} filtered remote cluster(s) as JSON.");

    private async Task ExportClustersAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<RemoteClusterDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredClusters;
        if (items.Count == 0)
            return;

        _isExportingClusters = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("remote-clusters", extension);

            await JS.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, contentType).ConfigureAwait(false);
            Snackbar.Add(successMessageFactory(items.Count), Severity.Success);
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
            _isExportingClusters = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private Task ExportPoliciesCsvAsync()
        => ExportPoliciesAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _policyExportColumns),
            count => $"Exported {count} filtered replication polic{(count == 1 ? "y" : "ies")} as CSV.");

    private Task ExportPoliciesJsonAsync()
        => ExportPoliciesAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _policyExportColumns),
            count => $"Exported {count} filtered replication polic{(count == 1 ? "y" : "ies")} as JSON.");

    private async Task ExportPoliciesAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<ReplicationPolicyDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredPolicies;
        if (items.Count == 0)
            return;

        _isExportingPolicies = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("replication-policies", extension);

            await JS.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, contentType).ConfigureAwait(false);
            Snackbar.Add(successMessageFactory(items.Count), Severity.Success);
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
            _isExportingPolicies = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private static Color GetHealthColor(string state) => state switch
    {
        "Healthy" => Color.Success,
        "Degraded" => Color.Warning,
        "Unreachable" => Color.Error,
        _ => Color.Default
    };

    private bool MatchesClusterFilters(RemoteClusterDto cluster)
    {
        if (!string.IsNullOrWhiteSpace(_clusterHealthFilter)
            && !string.Equals(cluster.HealthState, _clusterHealthFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_clusterSearchText))
            return true;

        return Contains(cluster.ClusterId, _clusterSearchText)
            || Contains(cluster.Endpoint, _clusterSearchText)
            || Contains(cluster.Region, _clusterSearchText)
            || Contains(cluster.Role, _clusterSearchText)
            || Contains(cluster.HealthState, _clusterSearchText);
    }

    private bool MatchesPolicyFilters(ReplicationPolicyDto policy)
    {
        var status = GetPolicyStatusLabel(policy);

        if (!string.IsNullOrWhiteSpace(_policyStatusFilter)
            && !string.Equals(status, _policyStatusFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_policySearchText))
            return true;

        return Contains(policy.PolicyName, _policySearchText)
            || Contains(policy.SourceClusterId, _policySearchText)
            || Contains(policy.TargetClusterId, _policySearchText)
            || Contains(policy.Mode, _policySearchText)
            || Contains(status, _policySearchText)
            || policy.Topics.Any(topic => Contains(topic, _policySearchText));
    }

    private static string GetPolicyStatusLabel(ReplicationPolicyDto policy)
        => policy.IsRunning ? "Running" : policy.IsActive ? "Active" : "Inactive";

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);
}
