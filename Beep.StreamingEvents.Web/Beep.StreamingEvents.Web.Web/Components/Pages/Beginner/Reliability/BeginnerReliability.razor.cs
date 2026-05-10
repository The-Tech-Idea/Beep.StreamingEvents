using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.Reliability;

public partial class BeginnerReliability : BeginnerClusterScopedComponentBase
{
    [Inject] private IBeginnerReliabilityDashboardPageService PageService { get; set; } = default!;
    [Inject] private IBeginnerReliabilityDashboardDomainService DomainService { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;

    private BeginnerReliabilityDashboardSnapshot _snapshot = new(0, 0, 0, 0);
    private BeginnerReliabilityDashboardViewState _viewState = new(
        new BeginnerReliabilityNextStep(
            Label: "Loading",
            Title: "Checking reliability signals",
            Description: "We are loading the beginner reliability overview now.",
            ActionText: "Open guided tour",
            Route: NavConstants.BeginnerHome,
            Color: Color.Primary,
            ActionVariant: Variant.Outlined),
        []);
    private bool _loading;
    private string? _error;

    private BeginnerReliabilityNextStep NextStep => _viewState.NextStep;
    private bool ShowDlqAction => _snapshot.DlqCount > 0;
    private string DlqCardDescription => ShowDlqAction
        ? "Some messages failed processing and need attention."
        : "All messages processed successfully!";
    private string SagaCardDescription => _snapshot.SagaCount > 0
        ? $"{_snapshot.SagaCount} active saga workflow(s) are coordinating multi-step work right now."
        : "No active saga workflows.";

    protected override async Task OnInitializedAsync()
        => await LoadDataAsync().ConfigureAwait(false);

    private async Task RetryAsync()
        => await LoadDataAsync().ConfigureAwait(false);

    private async Task LoadDataAsync()
    {
        _loading = true;
        _error = null;

        if (!HasClusterContext)
        {
            _loading = false;
            return;
        }

        try
        {
            _snapshot = await PageService.LoadSnapshotAsync().ConfigureAwait(false);
            _viewState = DomainService.BuildViewState(_snapshot, CurrentClusterId, loadFailed: false);
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _viewState = DomainService.BuildViewState(_snapshot, CurrentClusterId, loadFailed: true);
        }
        finally
        {
            _loading = false;
        }
    }

    private void OpenDlq()
        => Nav.NavigateTo(NavConstants.BeginnerClusterDlq(CurrentClusterId));

    private void OpenSagas()
        => Nav.NavigateTo(NavConstants.BeginnerClusterSagas(CurrentClusterId));

    private async Task OpenAdvancedReliabilityAsync()
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(NavConstants.Reliability);
    }

    private void OpenNextStep()
        => Nav.NavigateTo(NextStep.Route);
}