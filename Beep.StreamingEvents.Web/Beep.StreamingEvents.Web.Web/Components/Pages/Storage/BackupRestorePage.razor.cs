using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Storage;

public sealed partial class BackupRestorePage
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _showBackupDialog;
    private bool _showRestoreDialog;
    private bool _isLoading;
    private string? _error;
    private BackupInfoDto? _selectedBackup;
    private IReadOnlyList<BackupInfoDto> _backupHistory = [];

    private BackupInfoDto? _lastBackup =>
        _backupHistory.OrderByDescending(b => b.Timestamp).FirstOrDefault();

    protected override async Task OnInitializedAsync()
    {
        await Reload();
    }

    private async Task Reload()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetBackupHistoryAsync();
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
            await Reload();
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
            await Reload();
        }
    }

    private async Task DeleteBackup(string backupId)
    {
        var result = await AdminClient.DeleteBackupAsync(backupId);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to delete backup";
            return;
        }

        Snackbar.Add("Backup deleted.", Severity.Warning);
        await Reload();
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
}
