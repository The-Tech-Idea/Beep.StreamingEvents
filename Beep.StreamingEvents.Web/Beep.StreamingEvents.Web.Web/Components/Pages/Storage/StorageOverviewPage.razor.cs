using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Storage;

public sealed partial class StorageOverviewPage
{
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Storage();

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
    private int HealthyProviderCount => _providers.Count(provider => provider.IsHealthy);
    private IReadOnlyList<StorageProviderDto> InventoryProviders => _providers
        .OrderByDescending(provider => provider.IsActive)
        .ThenBy(provider => provider.ProviderName, StringComparer.OrdinalIgnoreCase)
        .ToList();
    private IReadOnlyList<StorageSnapshotRow> SnapshotRows =>
    [
        new(
            "Active backend",
            _activeProvider?.ProviderName ?? "—",
            _activeProvider is null
                ? "No provider is configured."
                : $"{_activeProvider.ProviderType} · {_activeProvider.Status}",
            Color.Primary),
        new(
            "Capacity",
            FormatBytes(_activeProvider?.TotalSizeBytes ?? 0),
            $"{_activeProvider?.SegmentCount ?? 0} segment(s) on the active backend.",
            Color.Secondary),
        new(
            "Providers",
            _providers.Count.ToString("N0"),
            $"{HealthyProviderCount} healthy provider(s) configured.",
            HealthyProviderCount == _providers.Count && _providers.Count > 0 ? Color.Success : Color.Warning),
        new(
            "Retention",
            _retentionMetrics is null ? "No snapshot" : $"{_retentionMetrics.TotalCyclesRun:N0} cycles",
            _retentionMetrics is null
                ? "Retention metrics are unavailable."
                : $"{_retentionMetrics.TotalSegmentsDeleted:N0} segments deleted · {FormatBytes(_retentionMetrics.TotalBytesFreed)} freed.",
            Color.Info)
    ];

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
            var providersTask = AdminClient.GetStorageProvidersAsync();
            var retentionTask = AdminClient.GetRetentionMetricsAsync();

            await Task.WhenAll(providersTask, retentionTask).ConfigureAwait(false);

            var providersResult = await providersTask.ConfigureAwait(false);
            if (!providersResult.IsSuccess || providersResult.Value is null)
            {
                _providers = [];
                _error = providersResult.ErrorMessage ?? "Failed to load storage providers";
            }
            else
            {
                _providers = providersResult.Value;
            }

            var retentionResult = await retentionTask.ConfigureAwait(false);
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
            await Reload().ConfigureAwait(false);
    }

    private void OpenMigrationDialog() => _showMigrationDialog = true;

    private async Task CloseMigrationDialog(bool changed)
    {
        _showMigrationDialog = false;
        if (changed)
            await Reload().ConfigureAwait(false);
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

internal sealed record StorageSnapshotRow(
    string Title,
    string Value,
    string Detail,
    Color AccentColor);
