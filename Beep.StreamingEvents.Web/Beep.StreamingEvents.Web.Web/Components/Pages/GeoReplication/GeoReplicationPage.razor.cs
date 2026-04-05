using Microsoft.AspNetCore.Components;
using MudBlazor;
using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.GeoReplication;

public partial class GeoReplicationPage
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _isLoading;
    private string? _error;
    private IReadOnlyList<RemoteClusterDto> _clusters = [];
    private IReadOnlyList<ReplicationPolicyDto> _policies = [];
    private ReplicationStatusDto? _selectedPolicyStatus;

    protected override async Task OnInitializedAsync()
    {
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var clustersTask = AdminClient.ListRemoteClustersAsync();
            var policiesTask = AdminClient.ListReplicationPoliciesAsync();

            await Task.WhenAll(clustersTask, policiesTask);

            var clustersResult = await clustersTask;
            if (!clustersResult.IsSuccess || clustersResult.Value is null)
            {
                _clusters = [];
                _error = clustersResult.ErrorMessage ?? "Failed to load remote clusters";
            }
            else
            {
                _clusters = clustersResult.Value;
            }

            var policiesResult = await policiesTask;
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
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true });
        var result = await dialog.Result;
        if (result is not null && !result.Canceled)
        {
            Snackbar.Add("Remote cluster registered.", Severity.Success);
            await ReloadAsync();
        }
    }

    private async Task OpenCreatePolicyDialog()
    {
        var dialog = await DialogService.ShowAsync<CreatePolicyDialog>("Create Replication Policy",
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true });
        var result = await dialog.Result;
        if (result is not null && !result.Canceled)
        {
            Snackbar.Add("Replication policy created.", Severity.Success);
            await ReloadAsync();
        }
    }

    private async Task RemoveCluster(string clusterId)
    {
        var result = await AdminClient.RemoveClusterAsync(clusterId);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to remove remote cluster";
            return;
        }

        Snackbar.Add("Remote cluster removed.", Severity.Warning);
        await ReloadAsync();
    }

    private async Task ViewStatus(string policyName)
    {
        var result = await AdminClient.GetReplicationStatusAsync(policyName);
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
        var result = await AdminClient.PauseReplicationAsync(policyName);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to pause replication policy";
            return;
        }

        Snackbar.Add("Replication policy paused.", Severity.Info);
        await ReloadAsync();
    }

    private async Task ResumePolicy(string policyName)
    {
        var result = await AdminClient.ResumeReplicationAsync(policyName);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to resume replication policy";
            return;
        }

        Snackbar.Add("Replication policy resumed.", Severity.Success);
        await ReloadAsync();
    }

    private async Task DeletePolicy(string policyName)
    {
        var result = await AdminClient.DeleteReplicationPolicyAsync(policyName);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to delete replication policy";
            return;
        }

        if (_selectedPolicyStatus?.PolicyName == policyName)
            _selectedPolicyStatus = null;

        Snackbar.Add("Replication policy deleted.", Severity.Warning);
        await ReloadAsync();
    }

    private static Color GetHealthColor(string state) => state switch
    {
        "Healthy" => Color.Success,
        "Degraded" => Color.Warning,
        "Unreachable" => Color.Error,
        _ => Color.Default
    };
}
