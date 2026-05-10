using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Functions;

public partial class FunctionDetail
{
    [Parameter] public string Name { get; set; } = string.Empty;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private FunctionDetailDto? _function;
    private bool _isLoading;
    private bool _isWorking;
    private string? _error;

    private IReadOnlyList<BreadcrumbItem> Breadcrumbs => BreadcrumbFactory.FunctionDetail(Name);

    protected override async Task OnParametersSetAsync()
    {
        await LoadFunctionAsync().ConfigureAwait(false);
    }

    private async Task LoadFunctionAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetFunctionStatusAsync(Name).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _function = null;
                _error = result.ErrorMessage ?? $"Failed to load function '{Name}'";
                return;
            }

            _function = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task Start(string name) => await RunFunctionActionAsync(() => AdminClient.StartFunctionAsync(name), $"Failed to start function '{name}'", false, $"Function '{name}' started.").ConfigureAwait(false);
    private async Task Stop(string name) => await RunFunctionActionAsync(() => AdminClient.StopFunctionAsync(name), $"Failed to stop function '{name}'", false, $"Function '{name}' stopped.", Severity.Info).ConfigureAwait(false);
    private async Task Pause(string name) => await RunFunctionActionAsync(() => AdminClient.PauseFunctionAsync(name), $"Failed to pause function '{name}'", false, $"Function '{name}' paused.", Severity.Info).ConfigureAwait(false);
    private async Task Resume(string name) => await RunFunctionActionAsync(() => AdminClient.ResumeFunctionAsync(name), $"Failed to resume function '{name}'", false, $"Function '{name}' resumed.").ConfigureAwait(false);

    private async Task Delete(string name)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Function",
            $"Delete function '{name}'? This cannot be undone.",
            yesText: "Delete",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed != true)
            return;

        var deleted = await RunFunctionActionAsync(() => AdminClient.DeleteFunctionAsync(name), $"Failed to delete function '{name}'", true, $"Function '{name}' deleted.", Severity.Warning).ConfigureAwait(false);
        if (deleted)
            Nav.NavigateTo(NavConstants.Functions);
    }

    private async Task<bool> RunFunctionActionAsync(
        Func<Task<TheTechIdea.Beep.StreamandEvents.Admin.OperationResult<bool>>> action,
        string failureMessage,
        bool skipReload,
        string successMessage,
        Severity successSeverity = Severity.Success)
    {
        _isWorking = true;
        _error = null;

        try
        {
            var result = await action().ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? failureMessage;
                return false;
            }

            if (!skipReload)
                await LoadFunctionAsync().ConfigureAwait(false);

            Snackbar.Add(successMessage, successSeverity);

            return true;
        }
        finally
        {
            _isWorking = false;
        }
    }
}
