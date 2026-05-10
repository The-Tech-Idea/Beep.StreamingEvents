using System.Globalization;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Beep.StreamingEvents.Web.Web.Services.PageServices;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Connectors;

public partial class ConnectorList
{
    private static readonly IReadOnlyList<TableExportColumn<ConnectorSummaryDto>> _connectorExportColumns =
        ConnectorColumnRegistry.Columns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Connectors();

    [Inject] private IStreamingAdminClient AdminClient    { get; set; } = default!;
    [Inject] private IDialogService         DialogService  { get; set; } = default!;
    [Inject] private ISnackbar              Snackbar       { get; set; } = default!;
    [Inject] private NavigationManager      Nav            { get; set; } = default!;
    [Inject] private IExportPageService     ExportService  { get; set; } = default!;

    private IReadOnlyList<ConnectorSummaryDto> _items = [];
    private bool _isLoading;
    private string? _error;
    private string _searchText = string.Empty;
    private string _statusFilter = string.Empty;
    private string _directionFilter = string.Empty;

    private IReadOnlyList<ConnectorSummaryDto> FilteredItems => _items
        .Where(MatchesFilters)
        .ToList();

    private IReadOnlyList<string> AvailableStatuses => _items
        .Select(item => item.Status)
        .Where(status => !string.IsNullOrWhiteSpace(status))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(status => status, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private IReadOnlyList<string> AvailableDirections => _items
        .Select(item => item.Direction)
        .Where(direction => !string.IsNullOrWhiteSpace(direction))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(direction => direction, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private int RunningConnectorCount => FilteredItems.Count(item => string.Equals(item.Status, "Running", StringComparison.OrdinalIgnoreCase));
    private int SourceConnectorCount => FilteredItems.Count(item => string.Equals(item.Direction, "Source", StringComparison.OrdinalIgnoreCase));
    private long FilteredFailedRecordCount => FilteredItems.Sum(item => item.RecordsFailed);

    private string EmptyStateMessage => _items.Count == 0
        ? "No connectors deployed."
        : "No connectors match the current filters.";

    protected override async Task OnInitializedAsync()
    {
        await LoadConnectorsAsync();
    }

    private async Task LoadConnectorsAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.ListConnectorsAsync();
            if (!result.IsSuccess || result.Value is null)
            {
                _items = [];
                _error = result.ErrorMessage ?? "Failed to load connectors";
                return;
            }

            _items = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task OpenCreateDialog()
    {
        var dialog = await DialogService.ShowAsync<CreateConnectorDialog>("Deploy Connector",
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true });
        var result = await dialog.Result;
        if (result is not null && !result.Canceled)
        {
            Snackbar.Add("Connector deployed.", Severity.Success);
            await LoadConnectorsAsync();
        }
    }

    private void ViewDetail(ConnectorSummaryDto? item)
    {
        if (item is null)
        {
            return;
        }

        Nav.NavigateTo(NavConstants.ConnectorDetail(item.Name));
    }

    private async Task Pause(string name)
    {
        var result = await AdminClient.PauseConnectorAsync(name);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? $"Failed to pause connector '{name}'";
            return;
        }

        Snackbar.Add($"Connector '{name}' paused.", Severity.Info);
        await LoadConnectorsAsync();
    }

    private async Task Resume(string name)
    {
        var result = await AdminClient.ResumeConnectorAsync(name);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? $"Failed to resume connector '{name}'";
            return;
        }

        Snackbar.Add($"Connector '{name}' resumed.", Severity.Success);
        await LoadConnectorsAsync();
    }

    private async Task Restart(string name)
    {
        var result = await AdminClient.RestartConnectorAsync(name);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? $"Failed to restart connector '{name}'";
            return;
        }

        Snackbar.Add($"Connector '{name}' restarted.", Severity.Info);
        await LoadConnectorsAsync();
    }

    private async Task Delete(string name)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Connector",
            $"Delete connector '{name}'? This cannot be undone.",
            yesText: "Delete",
            cancelText: "Cancel");

        if (confirmed != true)
            return;

        var result = await AdminClient.DeleteConnectorAsync(name);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? $"Failed to delete connector '{name}'";
            return;
        }

        Snackbar.Add($"Connector '{name}' deleted.", Severity.Warning);
        await LoadConnectorsAsync();
    }

    private Task ExportConnectorsCsvAsync()
    {
        var items = FilteredItems;
        return ExportService.ExportAsync(
            "connectors", "csv", "text/csv;charset=utf-8",
            items, i => TableExportHelpers.ToCsv(i, _connectorExportColumns),
            $"Exported {items.Count} filtered connector(s) as CSV.",
            () => InvokeAsync(StateHasChanged));
    }

    private Task ExportConnectorsJsonAsync()
    {
        var items = FilteredItems;
        return ExportService.ExportAsync(
            "connectors", "json", "application/json;charset=utf-8",
            items, i => TableExportHelpers.ToJson(i, _connectorExportColumns),
            $"Exported {items.Count} filtered connector(s) as JSON.",
            () => InvokeAsync(StateHasChanged));
    }

    private static Color GetStatusColor(string status) => status switch
    {
        "Running" => Color.Success,
        "Paused"  => Color.Warning,
        "Failed"  => Color.Error,
        _         => Color.Default
    };

    private static string FormatTimestamp(DateTimeOffset? value)
        => value.HasValue
            ? value.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)
            : "Never";

    private bool MatchesFilters(ConnectorSummaryDto item)
    {
        if (!string.IsNullOrWhiteSpace(_statusFilter)
            && !string.Equals(item.Status, _statusFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(_directionFilter)
            && !string.Equals(item.Direction, _directionFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_searchText))
            return true;

        return Contains(item.Name, _searchText)
            || Contains(item.Type, _searchText)
            || Contains(item.Topic, _searchText)
            || Contains(item.Status, _searchText)
            || Contains(item.Direction, _searchText);
    }

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);
}
