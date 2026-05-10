using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Functions;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Functions;

public partial class FunctionList
{
    private static readonly IReadOnlyList<TableExportColumn<FunctionSummaryDto>> _functionExportColumns =
        FunctionColumnRegistry.Columns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Functions();

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IFunctionCatalogDomainService DomainService { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private IReadOnlyList<FunctionSummaryDto> _items = [];
    private bool _isLoading;
    private bool _isExporting;
    private string? _error;
    private string _searchText = string.Empty;
    private string _statusFilter = string.Empty;

    private IReadOnlyList<FunctionSummaryDto> FilteredItems =>
        DomainService.FilterFunctions(_items, _searchText, _statusFilter);

    private IReadOnlyList<string> AvailableStatuses =>
        DomainService.GetAvailableStatuses(_items);

    private int RunningFunctionCount => DomainService.GetRunningFunctionCount(FilteredItems);
    private long FilteredProcessedCount => DomainService.GetProcessedCount(FilteredItems);
    private long FilteredErrorCount => DomainService.GetErrorCount(FilteredItems);

    private string EmptyStateMessage => DomainService.GetEmptyStateMessage(_items.Count);
    private string SummaryText => DomainService.GetShowingSummary(FilteredItems.Count, _items.Count);

    protected override async Task OnInitializedAsync()
    {
        await LoadFunctionsAsync().ConfigureAwait(false);
    }

    private async Task LoadFunctionsAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.ListFunctionsAsync().ConfigureAwait(false);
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
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true }).ConfigureAwait(false);
        var result = await dialog.Result.ConfigureAwait(false);
        if (result is { Canceled: false })
        {
            Snackbar.Add("Function deployed.", Severity.Success);
            await LoadFunctionsAsync().ConfigureAwait(false);
        }
    }

    private Task Start(string name)
        => RunFunctionActionAsync(() => AdminClient.StartFunctionAsync(name), $"Failed to start function '{name}'", $"Function '{name}' started.");

    private Task Stop(string name)
        => RunFunctionActionAsync(() => AdminClient.StopFunctionAsync(name), $"Failed to stop function '{name}'", $"Function '{name}' stopped.", Severity.Info);

    private Task Pause(string name)
        => RunFunctionActionAsync(() => AdminClient.PauseFunctionAsync(name), $"Failed to pause function '{name}'", $"Function '{name}' paused.", Severity.Info);

    private Task Resume(string name)
        => RunFunctionActionAsync(() => AdminClient.ResumeFunctionAsync(name), $"Failed to resume function '{name}'", $"Function '{name}' resumed.");
    private async Task Delete(string name)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Function",
            $"Delete function '{name}'? This cannot be undone.",
            yesText: "Delete",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed != true)
            return;

        await RunFunctionActionAsync(() => AdminClient.DeleteFunctionAsync(name), $"Failed to delete function '{name}'", $"Function '{name}' deleted.", Severity.Warning).ConfigureAwait(false);
    }

    private async Task RunFunctionActionAsync(
        Func<Task<TheTechIdea.Beep.StreamandEvents.Admin.OperationResult<bool>>> action,
        string failureMessage,
        string successMessage,
        Severity successSeverity = Severity.Success)
    {
        var result = await action().ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? failureMessage;
            return;
        }

        Snackbar.Add(successMessage, successSeverity);
        await LoadFunctionsAsync().ConfigureAwait(false);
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

}
