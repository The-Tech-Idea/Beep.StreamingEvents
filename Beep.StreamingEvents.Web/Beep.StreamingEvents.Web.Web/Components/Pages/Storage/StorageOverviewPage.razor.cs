using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Storage;

public sealed partial class StorageOverviewPage
{
    private static readonly IReadOnlyList<TableExportColumn<StorageProviderDto>> _providerExportColumns =
        StorageColumnRegistry.ProviderColumns;

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _showSwitchDialog;
    private bool _showMigrationDialog;
    private bool _isLoading;
    private bool _isExporting;
    private string? _error;
    private string _searchText = string.Empty;
    private string _statusFilter = string.Empty;
    private string _typeFilter = string.Empty;
    private IReadOnlyList<StorageProviderDto> _providers = [];
    private RetentionMetricsDto? _retentionMetrics;

    private IReadOnlyList<StorageProviderDto> FilteredProviders => _providers
        .Where(MatchesProviderFilters)
        .ToList();

    private IReadOnlyList<string> AvailableStatuses => _providers
        .Select(provider => provider.Status)
        .Where(status => !string.IsNullOrWhiteSpace(status))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(status => status, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private IReadOnlyList<string> AvailableTypes => _providers
        .Select(provider => provider.ProviderType)
        .Where(providerType => !string.IsNullOrWhiteSpace(providerType))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(providerType => providerType, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private string ProvidersEmptyStateMessage => _providers.Count == 0
        ? "No storage providers found."
        : "No storage providers match the current filters.";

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

    private Task ExportProvidersCsvAsync()
        => ExportProvidersAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _providerExportColumns),
            count => $"Exported {count} filtered storage provider(s) as CSV.");

    private Task ExportProvidersJsonAsync()
        => ExportProvidersAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _providerExportColumns),
            count => $"Exported {count} filtered storage provider(s) as JSON.");

    private async Task ExportProvidersAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<StorageProviderDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredProviders;
        if (items.Count == 0)
            return;

        _isExporting = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("storage-providers", extension);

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

    private bool MatchesProviderFilters(StorageProviderDto provider)
    {
        if (!string.IsNullOrWhiteSpace(_statusFilter)
            && !string.Equals(provider.Status, _statusFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(_typeFilter)
            && !string.Equals(provider.ProviderType, _typeFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_searchText))
            return true;

        return Contains(provider.ProviderName, _searchText)
            || Contains(provider.ProviderType, _searchText)
            || Contains(provider.Status, _searchText)
            || Contains(provider.DataDirectory, _searchText);
    }

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);
}
