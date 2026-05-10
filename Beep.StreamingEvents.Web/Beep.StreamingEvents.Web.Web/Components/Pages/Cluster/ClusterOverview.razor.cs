using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public sealed partial class ClusterOverview : ComponentBase
{
    [Inject] private IBeginnerHomePageService PageService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Cluster();

    private BeginnerHomeSnapshot _snapshot = new(null, [], 0, 0, 0, 0, 0);
    private bool _isLoading;
    private string? _error;
    private IReadOnlyList<ClusterRecordRow> ClusterRows => ClusterRecordMapper.BuildRows(_snapshot);

    protected override async Task OnInitializedAsync()
    {
        await LoadOverviewAsync().ConfigureAwait(false);
    }

    private async Task LoadOverviewAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await PageService.LoadSnapshotAsync().ConfigureAwait(false);
            _snapshot = result.Snapshot;
            _error = result.ErrorMessage;
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _snapshot = new BeginnerHomeSnapshot(null, [], 0, 0, 0, 0, 0);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void OpenCluster(ClusterRecordRow? cluster)
    {
        if (cluster is null)
            return;

        Nav.NavigateTo(cluster.Route);
    }
}
