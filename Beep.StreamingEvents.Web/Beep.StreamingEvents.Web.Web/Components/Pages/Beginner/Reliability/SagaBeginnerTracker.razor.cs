using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.Reliability;

public partial class SagaBeginnerTracker : BeginnerClusterScopedComponentBase
{
    [Inject] private IBeginnerSagaPageService PageService { get; set; } = default!;
    [Inject] private IBeginnerSagaDomainService DomainService { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;

    private List<SagaInstanceDto> _sagas = [];
    private BeginnerSagaViewState _viewState = new(
        new BeginnerSagaSummary(
            Kicker: "Loading",
            Title: "Checking workflow coordination",
            Description: "We are loading the beginner saga workflow tracker now.",
            Color: Color.Primary,
            ActionText: "Open reliability overview",
            ActionRoute: NavConstants.BeginnerReliability,
            UseAdvancedMode: false,
            RunningCount: 0,
            FailedCount: 0,
            DistinctSagaTypeCount: 0),
        new BeginnerSagaEmptyState(
            Title: "No active workflows",
            Description: "Sagas help you manage complex multi-step processes."));
    private bool _loading;
    private string? _error;

    private BeginnerSagaViewState ViewState => _viewState;

    protected override async Task OnInitializedAsync()
        => await LoadSagasAsync().ConfigureAwait(false);

    private async Task ReloadAsync()
        => await LoadSagasAsync().ConfigureAwait(false);

    private async Task LoadSagasAsync()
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
            _sagas = (await PageService.LoadSagasAsync().ConfigureAwait(false)).ToList();
            _viewState = DomainService.BuildViewState(_sagas, CurrentClusterId, loadFailed: false);
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _sagas = [];
            _viewState = DomainService.BuildViewState(_sagas, CurrentClusterId, loadFailed: true);
        }
        finally
        {
            _loading = false;
        }
    }

    private Color GetStatusColor(string? status)
        => DomainService.GetStatusColor(status);

    private string GetCurrentStepLabel(string? currentStep)
        => DomainService.GetCurrentStepLabel(currentStep);

    private async Task OpenSummaryActionAsync()
    {
        if (ViewState.Summary.UseAdvancedMode)
        {
            await OpenAdvancedAsync(ViewState.Summary.ActionRoute).ConfigureAwait(false);
            return;
        }

        Nav.NavigateTo(ViewState.Summary.ActionRoute);
    }

    private async Task OpenAdvancedAsync(string route)
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(route);
    }
}