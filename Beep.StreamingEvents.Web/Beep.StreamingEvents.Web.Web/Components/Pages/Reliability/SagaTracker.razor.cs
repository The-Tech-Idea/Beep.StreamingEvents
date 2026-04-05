using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Store.Reliability;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Reliability;

public sealed partial class SagaTracker : FluxorComponent
{
    [Inject] private IState<ReliabilityState> _state { get; set; } = default!;
    [Inject] private IDispatcher Dispatcher { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private string _searchTerm = string.Empty;
    private string _statusFilter = string.Empty;
    private readonly HashSet<string> _expanded = [];
    private SagaInstanceDto? _compensateSaga;
    private MudMessageBox? _compensateBox;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Dispatcher.Dispatch(new LoadSagasAction());
    }

    private IEnumerable<SagaInstanceDto> FilteredSagas =>
        (_state.Value.SagaInstances?.Items ?? []).Where(s =>
            (string.IsNullOrEmpty(_statusFilter) || s.Status == _statusFilter) &&
            (string.IsNullOrWhiteSpace(_searchTerm) ||
             s.SagaType.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase) ||
             s.SagaId.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase)));

    private bool IsExpanded(string sagaId) => _expanded.Contains(sagaId);

    private void ToggleSaga(string sagaId)
    {
        if (!_expanded.Remove(sagaId))
            _expanded.Add(sagaId);
    }

    private async Task PromptCompensate(SagaInstanceDto saga)
    {
        _compensateSaga = saga;
        StateHasChanged();

        var result = await _compensateBox!.ShowAsync();
        if (result == true)
        {
            if (!Guid.TryParse(saga.SagaId, out var sagaGuid))
            {
                Snackbar.Add($"Invalid saga ID format: {saga.SagaId}", Severity.Error);
                return;
            }
            Dispatcher.Dispatch(new CompensateSagaAction(sagaGuid));
            Snackbar.Add("Compensation initiated.", Severity.Warning);
        }

        _compensateSaga = null;
    }

    private static MudBlazor.Color StatusColor(string status) => status switch
    {
        "Running"      => MudBlazor.Color.Info,
        "Completed"    => MudBlazor.Color.Success,
        "Failed"       => MudBlazor.Color.Error,
        "Compensating" => MudBlazor.Color.Warning,
        _              => MudBlazor.Color.Default
    };

    private static string FormatDuration(SagaInstanceDto s)
    {
        var end = s.CompletedAt ?? DateTimeOffset.UtcNow;
        var span = end - s.StartedAt;
        if (span.TotalHours >= 1) return $"{(int)span.TotalHours}h {span.Minutes}m";
        if (span.TotalMinutes >= 1) return $"{(int)span.TotalMinutes}m {span.Seconds}s";
        return $"{(int)span.TotalSeconds}s";
    }
}
