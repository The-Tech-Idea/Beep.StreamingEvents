using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Storage;

public sealed partial class StorageOverviewPage
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private bool _showSwitchDialog;
    private bool _showMigrationDialog;
    private bool _isLoading;
    private string? _error;
    private IReadOnlyList<StorageProviderDto> _providers = [];
    private RetentionMetricsDto? _retentionMetrics;

    private StorageProviderDto? _activeProvider =>
        _providers.FirstOrDefault(p => p.IsActive)
        ?? _providers.FirstOrDefault();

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
            var providersTask = AdminClient.GetStorageProvidersAsync();
            var retentionTask = AdminClient.GetRetentionMetricsAsync();

            await Task.WhenAll(providersTask, retentionTask);

            var providersResult = await providersTask;
            if (!providersResult.IsSuccess || providersResult.Value is null)
            {
                _providers = [];
                _error = providersResult.ErrorMessage ?? "Failed to load storage providers";
            }
            else
            {
                _providers = providersResult.Value;
            }

            var retentionResult = await retentionTask;
            if (!retentionResult.IsSuccess || retentionResult.Value is null)
            {
                _retentionMetrics = null;
                _error ??= retentionResult.ErrorMessage ?? "Failed to load retention metrics";
            }
            else
            {
                _retentionMetrics = retentionResult.Value;
            }
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void OpenSwitchDialog() => _showSwitchDialog = true;

    private async Task CloseSwitchDialog(bool changed)
    {
        _showSwitchDialog = false;
        if (changed)
            await Reload();
    }

    private void OpenMigrationDialog() => _showMigrationDialog = true;

    private async Task CloseMigrationDialog(bool changed)
    {
        _showMigrationDialog = false;
        if (changed)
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
        "Active" => Color.Success,
        "Standby" => Color.Warning,
        "Stopped" => Color.Default,
        _ => Color.Secondary,
    };

    private static Color TypeColor(string type) => type switch
    {
        "InMemory" => Color.Info,
        "SQLite" => Color.Primary,
        "LiteDB" => Color.Secondary,
        _ => Color.Default,
    };
}
