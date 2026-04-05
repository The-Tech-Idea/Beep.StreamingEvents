using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Functions;

public partial class FunctionDetail
{
    [Parameter] public string Name { get; set; } = string.Empty;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private FunctionDetailDto? _function;
    private bool _isLoading;
    private bool _isWorking;
    private string? _error;

    protected override async Task OnParametersSetAsync()
    {
        await LoadFunctionAsync();
    }

    private async Task LoadFunctionAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetFunctionStatusAsync(Name);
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

    private async Task Start(string name) => await RunFunctionActionAsync(() => AdminClient.StartFunctionAsync(name), $"Failed to start function '{name}'", false);
    private async Task Stop(string name) => await RunFunctionActionAsync(() => AdminClient.StopFunctionAsync(name), $"Failed to stop function '{name}'", false);
    private async Task Pause(string name) => await RunFunctionActionAsync(() => AdminClient.PauseFunctionAsync(name), $"Failed to pause function '{name}'", false);
    private async Task Resume(string name) => await RunFunctionActionAsync(() => AdminClient.ResumeFunctionAsync(name), $"Failed to resume function '{name}'", false);

    private async Task Delete(string name)
    {
        var deleted = await RunFunctionActionAsync(() => AdminClient.DeleteFunctionAsync(name), $"Failed to delete function '{name}'", true);
        if (deleted)
            Nav.NavigateTo("/functions");
    }

    private async Task<bool> RunFunctionActionAsync(Func<Task<TheTechIdea.Beep.StreamandEvents.Admin.OperationResult<bool>>> action, string failureMessage, bool skipReload)
    {
        _isWorking = true;
        _error = null;

        try
        {
            var result = await action();
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? failureMessage;
                return false;
            }

            if (!skipReload)
                await LoadFunctionAsync();

            return true;
        }
        finally
        {
            _isWorking = false;
        }
    }
}
