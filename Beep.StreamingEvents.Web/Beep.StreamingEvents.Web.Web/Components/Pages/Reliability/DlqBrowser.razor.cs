using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Reliability;

public sealed partial class DlqBrowser
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private string _searchTerm = string.Empty;
    private readonly HashSet<string> _expanded = [];
    private DlqEntryDto? _replayEntry;
    private MudMessageBox? _purgeBox;
    private IReadOnlyList<DlqEntryDto> _entries = [];
    private bool _isLoading;
    private string? _error;

    private IEnumerable<DlqEntryDto> FilteredEntries =>
        _entries.Where(e =>
            string.IsNullOrWhiteSpace(_searchTerm) ||
            e.Topic.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase) ||
            (e.ErrorType?.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase) ?? false));

    protected override async Task OnInitializedAsync()
    {
        await LoadDlqAsync();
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
            await LoadDlqAsync();
        }
    }

    private async Task ConfirmPurge()
    {
        var result = await _purgeBox!.ShowAsync();
        if (result == true)
        {
            var purgeResult = await AdminClient.PurgeDlqAsync();
            if (!purgeResult.IsSuccess)
            {
                _error = purgeResult.ErrorMessage ?? "Failed to purge DLQ";
                return;
            }

            Snackbar.Add("Purge initiated.", Severity.Warning);
            await LoadDlqAsync();
        }
    }

    private async Task LoadDlqAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetDlqEntriesAsync();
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
