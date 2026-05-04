using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Functions;

public partial class FunctionList
{
    private static readonly IReadOnlyList<TableExportColumn<FunctionSummaryDto>> _functionExportColumns =
        FunctionColumnRegistry.Columns;

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private IReadOnlyList<FunctionSummaryDto> _items = [];
    private bool _isLoading;
    private bool _isExporting;
    private string? _error;
    private string _searchText = string.Empty;
    private string _statusFilter = string.Empty;

    private IReadOnlyList<FunctionSummaryDto> FilteredItems => _items
        .Where(MatchesFilters)
        .ToList();

    private IReadOnlyList<string> AvailableStatuses => _items
        .Select(item => item.Status)
        .Where(status => !string.IsNullOrWhiteSpace(status))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(status => status, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private int RunningFunctionCount => FilteredItems.Count(item => string.Equals(item.Status, "Running", StringComparison.OrdinalIgnoreCase));
    private long FilteredProcessedCount => FilteredItems.Sum(item => item.MessagesProcessed);
    private long FilteredErrorCount => FilteredItems.Sum(item => item.ErrorCount);

    private string EmptyStateMessage => _items.Count == 0
        ? "No functions deployed."
        : "No functions match the current filters.";

    protected override async Task OnInitializedAsync()
    {
        await LoadFunctionsAsync();
    }

    private async Task LoadFunctionsAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.ListFunctionsAsync();
            if (!result.IsSuccess || result.Value is null)
            {
                _items = [];
                _error = result.ErrorMessage ?? "Failed to load functions";
                return;
            }

            _items = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task OpenDeployDialog()
    {
        var dialog = await DialogService.ShowAsync<DeployFunctionDialog>("Deploy Function",
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true });
        var result = await dialog.Result;
        if (result is { Canceled: false })
        {
            Snackbar.Add("Function deployed.", Severity.Success);
            await LoadFunctionsAsync();
        }
    }

    private async Task Start(string name) => await RunFunctionActionAsync(() => AdminClient.StartFunctionAsync(name), $"Failed to start function '{name}'", $"Function '{name}' started.");
    private async Task Stop(string name) => await RunFunctionActionAsync(() => AdminClient.StopFunctionAsync(name), $"Failed to stop function '{name}'", $"Function '{name}' stopped.", Severity.Info);
    private async Task Pause(string name) => await RunFunctionActionAsync(() => AdminClient.PauseFunctionAsync(name), $"Failed to pause function '{name}'", $"Function '{name}' paused.", Severity.Info);
    private async Task Resume(string name) => await RunFunctionActionAsync(() => AdminClient.ResumeFunctionAsync(name), $"Failed to resume function '{name}'", $"Function '{name}' resumed.");
    private async Task Delete(string name)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Function",
            $"Delete function '{name}'? This cannot be undone.",
            yesText: "Delete",
            cancelText: "Cancel");

        if (confirmed != true)
            return;

        await RunFunctionActionAsync(() => AdminClient.DeleteFunctionAsync(name), $"Failed to delete function '{name}'", $"Function '{name}' deleted.", Severity.Warning);
    }

    private async Task RunFunctionActionAsync(
        Func<Task<TheTechIdea.Beep.StreamandEvents.Admin.OperationResult<bool>>> action,
        string failureMessage,
        string successMessage,
        Severity successSeverity = Severity.Success)
    {
        var result = await action();
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? failureMessage;
            return;
        }

        Snackbar.Add(successMessage, successSeverity);
        await LoadFunctionsAsync();
    }

    private Task ExportFunctionsCsvAsync()
        => ExportFunctionsAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _functionExportColumns),
            count => $"Exported {count} filtered function(s) as CSV.");

    private Task ExportFunctionsJsonAsync()
        => ExportFunctionsAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _functionExportColumns),
            count => $"Exported {count} filtered function(s) as JSON.");

    private async Task ExportFunctionsAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<FunctionSummaryDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredItems;
        if (items.Count == 0)
            return;

        _isExporting = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("functions", extension);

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

    private bool MatchesFilters(FunctionSummaryDto item)
    {
        if (!string.IsNullOrWhiteSpace(_statusFilter)
            && !string.Equals(item.Status, _statusFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_searchText))
            return true;

        return Contains(item.Name, _searchText)
            || Contains(item.Type, _searchText)
            || Contains(item.InputTopic, _searchText)
            || Contains(item.OutputTopic, _searchText)
            || Contains(item.Status, _searchText);
    }

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);
}
