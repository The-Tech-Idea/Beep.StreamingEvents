using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Storage;

public sealed partial class BackupRestorePage
{
    private static readonly IReadOnlyList<TableExportColumn<BackupInfoDto>> _backupExportColumns =
        StorageColumnRegistry.BackupColumns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.StorageBackup();

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private bool _showBackupDialog;
    private bool _showRestoreDialog;
    private bool _isLoading;
    private bool _isExporting;
    private string? _error;
    private string _searchText = string.Empty;
    private string _statusFilter = string.Empty;
    private BackupInfoDto? _selectedBackup;
    private IReadOnlyList<BackupInfoDto> _backupHistory = [];

    private IReadOnlyList<BackupInfoDto> FilteredBackupHistory => _backupHistory
        .Where(MatchesFilters)
        .ToList();

    private IReadOnlyList<string> AvailableStatuses => _backupHistory
        .Select(backup => backup.Status)
        .Where(status => !string.IsNullOrWhiteSpace(status))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(status => status, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private string BackupEmptyStateMessage => _backupHistory.Count == 0
        ? "No backups found. Click '+ New Backup' to create one."
        : "No backups match the current filters.";

    private BackupInfoDto? _lastBackup =>
        _backupHistory.OrderByDescending(b => b.Timestamp).FirstOrDefault();

    protected override async Task OnInitializedAsync()
    {
        await Reload().ConfigureAwait(false);
    }

    private async Task Reload()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetBackupHistoryAsync().ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _backupHistory = [];
                _error = result.ErrorMessage ?? "Failed to load backup history";
                return;
            }

            _backupHistory = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void OpenBackupDialog() => _showBackupDialog = true;

    private async Task CloseBackupDialog(bool started)
    {
        _showBackupDialog = false;
        if (started)
        {
            Snackbar.Add("Backup started.", Severity.Success);
            await Reload().ConfigureAwait(false);
        }
    }

    private void OpenRestoreDialog(BackupInfoDto backup)
    {
        _selectedBackup = backup;
        _showRestoreDialog = true;
    }

    private async Task CloseRestoreDialog(bool restored)
    {
        _showRestoreDialog = false;
        _selectedBackup = null;

        if (restored)
        {
            Snackbar.Add("Restore started.", Severity.Success);
            await Reload().ConfigureAwait(false);
        }
    }

    private async Task DeleteBackup(string backupId)
    {
        if (string.IsNullOrWhiteSpace(backupId))
            return;

        var trimmedBackupId = backupId.Trim();
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Backup",
            $"Are you sure you want to delete backup '{trimmedBackupId}'?",
            yesText: "Delete",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed != true)
            return;

        var result = await AdminClient.DeleteBackupAsync(trimmedBackupId).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to delete backup";
            return;
        }

        Snackbar.Add("Backup deleted.", Severity.Warning);
        await Reload().ConfigureAwait(false);
    }

    private Task ExportBackupsCsvAsync()
        => ExportBackupsAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _backupExportColumns),
            count => $"Exported {count} filtered backup record(s) as CSV.");

    private Task ExportBackupsJsonAsync()
        => ExportBackupsAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _backupExportColumns),
            count => $"Exported {count} filtered backup record(s) as JSON.");

    private async Task ExportBackupsAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<BackupInfoDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredBackupHistory;
        if (items.Count == 0)
            return;

        _isExporting = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("backups", extension);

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

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1_073_741_824 => $"{bytes / 1_073_741_824.0:F1} GB",
        >= 1_048_576 => $"{bytes / 1_048_576.0:F1} MB",
        >= 1_024 => $"{bytes / 1_024.0:F1} KB",
        _ => $"{bytes} B",
    };

    private static Color StatusColor(string status) => status switch
    {
        "Complete" => Color.Success,
        "Pending" => Color.Warning,
        "Failed" => Color.Error,
        _ => Color.Default,
    };

    private bool MatchesFilters(BackupInfoDto backup)
    {
        if (!string.IsNullOrWhiteSpace(_statusFilter)
            && !string.Equals(backup.Status, _statusFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_searchText))
            return true;

        return Contains(backup.BackupId, _searchText)
            || Contains(backup.Scope, _searchText)
            || Contains(backup.Status, _searchText);
    }

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);
}
