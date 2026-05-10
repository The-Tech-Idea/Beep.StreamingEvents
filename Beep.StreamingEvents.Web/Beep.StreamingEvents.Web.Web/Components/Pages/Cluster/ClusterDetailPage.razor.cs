using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public sealed partial class ClusterDetailPage : ComponentBase
{
    [Parameter] public string ClusterId { get; set; } = string.Empty;

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IBeginnerHomePageService PageService { get; set; } = default!;

    private BeginnerHomeSnapshot _snapshot = new(null, [], 0, 0, 0, 0, 0);
    private ClusterRecordRow? _selectedCluster;
    private IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Cluster();
    private bool _isLoading;
    private string? _error;
    private string _pageTitle = "Cluster";

    protected override async Task OnParametersSetAsync()
    {
        await LoadClusterAsync().ConfigureAwait(false);
    }

    private async Task LoadClusterAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await PageService.LoadSnapshotAsync().ConfigureAwait(false);

            _snapshot = result.Snapshot;
            _selectedCluster = ClusterRecordMapper.Find(_snapshot, ClusterId);

            _error = _selectedCluster is null
                ? $"Cluster '{ClusterId}' was not found."
                : string.IsNullOrWhiteSpace(result.ErrorMessage) ? null : result.ErrorMessage;

            _pageTitle = _selectedCluster?.Title ?? ClusterId;
            _breadcrumbs = BreadcrumbFactory.ClusterDetail(ClusterId, _selectedCluster?.Title);
        }
        catch (Exception ex)
        {
            _snapshot = new BeginnerHomeSnapshot(null, [], 0, 0, 0, 0, 0);
            _selectedCluster = null;
            _error = ex.Message;
            _pageTitle = ClusterId;
            _breadcrumbs = BreadcrumbFactory.ClusterDetail(ClusterId);
        }
        finally
        {
            _isLoading = false;
        }
    }
}