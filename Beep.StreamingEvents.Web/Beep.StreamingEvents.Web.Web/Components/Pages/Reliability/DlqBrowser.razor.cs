using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.JSInterop;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Reliability;

public sealed partial class DlqBrowser
{
    private static readonly IReadOnlyList<TableExportColumn<DlqEntryDto>> _dlqExportColumns =
        DlqColumnRegistry.Columns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Dlq();

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private string _searchTerm = string.Empty;
    private readonly HashSet<string> _expanded = [];
    private DlqEntryDto? _replayEntry;
    private MudMessageBox? _purgeBox;
    private IReadOnlyList<DlqEntryDto> _entries = [];
    private bool _isLoading;
    private bool _isExporting;
    private string? _error;

    private IEnumerable<DlqEntryDto> FilteredEntries =>
        _entries.Where(e =>
            string.IsNullOrWhiteSpace(_searchTerm) ||
            e.Topic.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase) ||
            (e.ErrorType?.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase) ?? false));

    private int FilteredEntryCount => FilteredEntries.Count();
    private int AffectedTopicCount => FilteredEntries
        .Select(entry => entry.Topic)
        .Where(topic => !string.IsNullOrWhiteSpace(topic))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Count();
    private int DistinctErrorTypeCount => FilteredEntries
        .Select(entry => entry.ErrorType)
        .Where(errorType => !string.IsNullOrWhiteSpace(errorType))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Count();
    private int HighestRetryCount => FilteredEntries.Any() ? FilteredEntries.Max(entry => entry.RetryCount) : 0;

    protected override async Task OnInitializedAsync()
    {
        await LoadDlqAsync().ConfigureAwait(false);
    }

    private bool IsExpanded(string entryId) => _expanded.Contains(entryId);

    private void ToggleEntry(string entryId)
    {
        if (!_expanded.Remove(entryId))
            _expanded.Add(entryId);
    }

    private void OpenReplayDialog(DlqEntryDto entry) => _replayEntry = entry;

    private async Task CloseReplayDialog(bool replayed)
    {
        _replayEntry = null;
        if (replayed)
        {
            Snackbar.Add("Message queued for replay.", Severity.Success);
            await LoadDlqAsync().ConfigureAwait(false);
        }
    }

    private async Task ConfirmPurge()
    {
        var result = await _purgeBox!.ShowAsync().ConfigureAwait(false);
        if (result == true)
        {
            var purgeResult = await AdminClient.PurgeDlqAsync().ConfigureAwait(false);
            if (!purgeResult.IsSuccess)
            {
                _error = purgeResult.ErrorMessage ?? "Failed to purge DLQ";
                return;
            }

            Snackbar.Add("Purge initiated.", Severity.Warning);
            await LoadDlqAsync().ConfigureAwait(false);
        }
    }

    private Task ExportDlqCsvAsync()
        => ExportDlqAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _dlqExportColumns),
            count => $"Exported {count} filtered DLQ entr{(count == 1 ? "y" : "ies")} as CSV.");

    private Task ExportDlqJsonAsync()
        => ExportDlqAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _dlqExportColumns),
            count => $"Exported {count} filtered DLQ entr{(count == 1 ? "y" : "ies")} as JSON.");

    private async Task ExportDlqAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<DlqEntryDto>, string> contentFactory,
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
            var fileName = TableExportHelpers.BuildFileName("dlq-entries", extension);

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

    private async Task LoadDlqAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetDlqEntriesAsync().ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _entries = [];
                _error = result.ErrorMessage ?? "Failed to load DLQ entries";
                return;
            }

            _entries = result.Value.Items;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private static string RelativeTime(DateTimeOffset dt)
    {
        var span = DateTimeOffset.UtcNow - dt;
        if (span.TotalDays >= 1)  return $"{(int)span.TotalDays}d ago";
        if (span.TotalHours >= 1) return $"{(int)span.TotalHours}h ago";
        return $"{(int)span.TotalMinutes}m ago";
    }
}
