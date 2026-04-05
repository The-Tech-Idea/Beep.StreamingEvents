using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Functions;

public partial class FunctionList
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;

    private IReadOnlyList<FunctionSummaryDto> _items = [];
    private bool _isLoading;
    private string? _error;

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
            await LoadFunctionsAsync();
    }

    private async Task Start(string name) => await RunFunctionActionAsync(() => AdminClient.StartFunctionAsync(name), $"Failed to start function '{name}'");
    private async Task Stop(string name) => await RunFunctionActionAsync(() => AdminClient.StopFunctionAsync(name), $"Failed to stop function '{name}'");
    private async Task Pause(string name) => await RunFunctionActionAsync(() => AdminClient.PauseFunctionAsync(name), $"Failed to pause function '{name}'");
    private async Task Resume(string name) => await RunFunctionActionAsync(() => AdminClient.ResumeFunctionAsync(name), $"Failed to resume function '{name}'");
    private async Task Delete(string name) => await RunFunctionActionAsync(() => AdminClient.DeleteFunctionAsync(name), $"Failed to delete function '{name}'");

    private async Task RunFunctionActionAsync(Func<Task<TheTechIdea.Beep.StreamandEvents.Admin.OperationResult<bool>>> action, string failureMessage)
    {
        var result = await action();
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? failureMessage;
            return;
        }

        await LoadFunctionsAsync();
    }
}
