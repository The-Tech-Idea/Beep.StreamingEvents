using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Beep.StreamingEvents.Web.Web.Store.Reliability;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Reliability;

public sealed partial class SagaTracker : FluxorComponent
{
    private static readonly IReadOnlyList<TableExportColumn<SagaInstanceDto>> _sagaExportColumns =
        SagaColumnRegistry.Columns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Sagas();

    [Inject] private IState<ReliabilityState> _state { get; set; } = default!;
    [Inject] private IDispatcher Dispatcher { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private string _searchTerm = string.Empty;
    private string _statusFilter = string.Empty;
    private readonly HashSet<string> _expanded = [];
    private SagaInstanceDto? _compensateSaga;
    private MudMessageBox? _compensateBox;
    private bool _isExporting;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        RefreshSagas();
    }

    private IEnumerable<SagaInstanceDto> FilteredSagas =>
        (_state.Value.SagaInstances?.Items ?? []).Where(s =>
            (string.IsNullOrEmpty(_statusFilter) || s.Status == _statusFilter) &&
            (string.IsNullOrWhiteSpace(_searchTerm) ||
             s.SagaType.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase) ||
             s.SagaId.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase)));

    private int FilteredSagaCount => FilteredSagas.Count();
    private int RunningSagaCount => FilteredSagas.Count(saga => string.Equals(saga.Status, "Running", StringComparison.OrdinalIgnoreCase));
    private int FailedSagaCount => FilteredSagas.Count(saga => string.Equals(saga.Status, "Failed", StringComparison.OrdinalIgnoreCase));
    private int DistinctSagaTypeCount => FilteredSagas
        .Select(saga => saga.SagaType)
        .Where(sagaType => !string.IsNullOrWhiteSpace(sagaType))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Count();

    private void RefreshSagas() => Dispatcher.Dispatch(new LoadSagasAction());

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

        var result = await _compensateBox!.ShowAsync().ConfigureAwait(false);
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

    private Task ExportSagasCsvAsync()
        => ExportSagasAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _sagaExportColumns),
            count => $"Exported {count} filtered saga instance(s) as CSV.");

    private Task ExportSagasJsonAsync()
        => ExportSagasAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _sagaExportColumns),
            count => $"Exported {count} filtered saga instance(s) as JSON.");

    private async Task ExportSagasAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<SagaInstanceDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredSagas.ToList();
        if (items.Count == 0)
            return;

        _isExporting = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("saga-instances", extension);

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
            _isExporting = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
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
