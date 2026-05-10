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

public sealed partial class OutboxMonitor : FluxorComponent
{
    private static readonly IReadOnlyList<TableExportColumn<OutboxEntryDto>> _outboxExportColumns =
        OutboxColumnRegistry.Columns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Outbox();

    [Inject] private IState<ReliabilityState> _state { get; set; } = default!;
    [Inject] private IDispatcher Dispatcher { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private string _searchTerm = string.Empty;
    private bool _pendingOnly;
    private bool _isExporting;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        RefreshOutbox();
    }

    private IEnumerable<OutboxEntryDto> FilteredEntries =>
        (_state.Value.OutboxEntries?.Items ?? []).Where(e =>
            (!_pendingOnly || !e.Dispatched) &&
            (string.IsNullOrWhiteSpace(_searchTerm) ||
             e.Topic.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase) ||
             (e.Key ?? string.Empty).Contains(_searchTerm, StringComparison.OrdinalIgnoreCase)));

    private int FilteredEntryCount => FilteredEntries.Count();
    private int PendingEntryCount => FilteredEntries.Count(entry => !entry.Dispatched);
    private int DispatchedEntryCount => FilteredEntries.Count(entry => entry.Dispatched);
    private int AffectedTopicCount => FilteredEntries
        .Select(entry => entry.Topic)
        .Where(topic => !string.IsNullOrWhiteSpace(topic))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Count();

    private void RefreshOutbox() => Dispatcher.Dispatch(new LoadOutboxAction());

    private Task ExportOutboxCsvAsync()
        => ExportOutboxAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _outboxExportColumns),
            count => $"Exported {count} filtered outbox entr{(count == 1 ? "y" : "ies")} as CSV.");

    private Task ExportOutboxJsonAsync()
        => ExportOutboxAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _outboxExportColumns),
            count => $"Exported {count} filtered outbox entr{(count == 1 ? "y" : "ies")} as JSON.");

    private async Task ExportOutboxAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<OutboxEntryDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredEntries.ToList();
        if (items.Count == 0)
            return;

        _isExporting = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("outbox-entries", extension);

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
}
