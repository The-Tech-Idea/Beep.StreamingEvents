using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.Reliability;

public partial class ReliabilityDashboard : BeginnerClusterScopedComponentBase
{
    [Inject] private IBeginnerReliabilityDashboardPageService PageService { get; set; } = default!;
    [Inject] private IBeginnerReliabilityDashboardDomainService DomainService { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;

    private BeginnerReliabilityDashboardSnapshot _snapshot = new(0, 0, 0, 0);
    private BeginnerReliabilityDashboardViewState _viewState = new(
        new BeginnerReliabilityNextStep(
            Label: "Loading",
            Title: "Checking reliability signals",
            Description: "We are loading failed-message, workflow, and outbox status now.",
            ActionText: "Open guided tour",
            Route: NavConstants.BeginnerGettingStarted,
            Color: Color.Primary,
            ActionVariant: Variant.Outlined),
        []);
    private bool _loading = true;
    private bool _loadFailed;

    private BeginnerReliabilityNextStep NextStep => _viewState.NextStep;
    private IReadOnlyList<BeginnerReliabilityAlert> Alerts => _viewState.Alerts;

    protected override async Task OnInitializedAsync()
    {
        if (!HasClusterContext)
        {
            _loading = false;
            return;
        }

        try
        {
            _snapshot = await PageService.LoadSnapshotAsync().ConfigureAwait(false);
        }
        catch
        {
            _loadFailed = true;
        }
        finally
        {
            RefreshViewState();
            _loading = false;
        }
    }

    private void RefreshViewState()
        => _viewState = DomainService.BuildViewState(_snapshot, CurrentClusterId, _loadFailed);

    private void OpenNextStep()
        => Nav.NavigateTo(NextStep.Route);

    private void OpenDlq()
        => Nav.NavigateTo(NavConstants.BeginnerClusterDlq(CurrentClusterId));

    private void OpenSagas()
        => Nav.NavigateTo(NavConstants.BeginnerClusterSagas(CurrentClusterId));

    private void OpenOutbox()
        => Nav.NavigateTo(NavConstants.BeginnerClusterOutbox(CurrentClusterId));

    private void OpenAlert(string route)
        => Nav.NavigateTo(route);

    private async Task OpenAdvancedReliabilityAsync()
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(NavConstants.Reliability);
    }
}