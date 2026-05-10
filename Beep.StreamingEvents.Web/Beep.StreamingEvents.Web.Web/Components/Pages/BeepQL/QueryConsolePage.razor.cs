using Beep.StreamingEvents.Web.Web.Store.Query;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Fluxor;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.BeepQL;

public partial class QueryConsolePage
{
    private static readonly IReadOnlyList<TableExportColumn<ContinuousQueryDto>> _continuousQueryExportColumns =
        ContinuousQueryColumnRegistry.Columns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.BeepQL();

    [Inject] private IState<QueryState> State { get; set; } = default!;
    [Inject] private IDispatcher Dispatcher { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private string _ql = string.Empty;
    private int _activeTabIndex;
    private string _continuousQuerySearchText = string.Empty;
    private string _continuousQueryStatusFilter = string.Empty;
    private bool _isExportingContinuousQueries;

    private IReadOnlyList<ContinuousQueryDto> ContinuousQueries => State.Value.ContinuousQueries ?? [];
    private IReadOnlyList<ContinuousQueryDto> FilteredContinuousQueries => ContinuousQueries
        .Where(MatchesContinuousQueryFilters)
        .ToList();
    private int LastResultRowCount => State.Value.LastResult?.Rows.Count ?? 0;
    private string LastElapsedText => State.Value.LastResult is { } result ? $"{result.ElapsedMs} ms" : "—";
    private int ActiveContinuousQueryCount => ContinuousQueries.Count(query => string.Equals(query.Status, "Running", StringComparison.OrdinalIgnoreCase));

    private IReadOnlyList<string> AvailableContinuousQueryStatuses => ContinuousQueries
        .Select(item => item.Status)
        .Where(status => !string.IsNullOrWhiteSpace(status))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(status => status, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private string ContinuousQueryEmptyStateMessage => ContinuousQueries.Count == 0
        ? "No continuous queries."
        : "No continuous queries match the current filters.";

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Dispatcher.Dispatch(new LoadContinuousQueriesAction());
    }

    private void OnTabChanged(int index) => _activeTabIndex = index;

    private void RetryCurrentTab()
    {
        if (_activeTabIndex == 1 || string.IsNullOrWhiteSpace(_ql))
        {
            RefreshCQ();
            return;
        }

        Execute();
    }

    private void Execute() => Dispatcher.Dispatch(new ExecuteQueryAction(_ql));
    private void Explain() => Dispatcher.Dispatch(new ExplainQueryAction(_ql));
    private void RefreshCQ() => Dispatcher.Dispatch(new LoadContinuousQueriesAction());

    private async Task DropCQ(string id)
    {
        var query = ContinuousQueries.FirstOrDefault(item => item.QueryId == id);
        var targetName = query?.Name ?? id;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Continuous Query",
            $"Delete continuous query '{targetName}'? This cannot be undone.",
            yesText: "Delete",
            cancelText: "Cancel");

        if (confirmed != true)
            return;

        Dispatcher.Dispatch(new DropContinuousQueryAction(id));
    }

    private Task ExportContinuousQueriesCsvAsync()
        => ExportContinuousQueriesAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _continuousQueryExportColumns),
            count => $"Exported {count} filtered continuous quer{(count == 1 ? "y" : "ies")} as CSV.");

    private Task ExportContinuousQueriesJsonAsync()
        => ExportContinuousQueriesAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _continuousQueryExportColumns),
            count => $"Exported {count} filtered continuous quer{(count == 1 ? "y" : "ies")} as JSON.");

    private async Task ExportContinuousQueriesAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<ContinuousQueryDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredContinuousQueries;
        if (items.Count == 0)
            return;

        _isExportingContinuousQueries = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("continuous-queries", extension);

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
            _isExportingContinuousQueries = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private bool MatchesContinuousQueryFilters(ContinuousQueryDto query)
    {
        if (!string.IsNullOrWhiteSpace(_continuousQueryStatusFilter)
            && !string.Equals(query.Status, _continuousQueryStatusFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_continuousQuerySearchText))
            return true;

        return Contains(query.Name, _continuousQuerySearchText)
            || Contains(query.QueryId, _continuousQuerySearchText)
            || Contains(query.Kind, _continuousQuerySearchText)
            || Contains(query.OutputTopic, _continuousQuerySearchText)
            || Contains(query.Status, _continuousQuerySearchText);
    }

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);
}
