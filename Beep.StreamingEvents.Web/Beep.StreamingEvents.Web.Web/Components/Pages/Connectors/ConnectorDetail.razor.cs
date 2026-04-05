using Microsoft.AspNetCore.Components;
using MudBlazor;
using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Connectors;

public partial class ConnectorDetail
{
    [Parameter] public string Name { get; set; } = string.Empty;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private ConnectorDetailDto? _connector;
    private bool _isLoading;
    private bool _isWorking;
    private string? _error;

    protected override async Task OnParametersSetAsync()
    {
        await LoadConnectorAsync();
    }

    private async Task LoadConnectorAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetConnectorStatusAsync(Name);
            if (!result.IsSuccess || result.Value is null)
            {
                _connector = null;
                _error = result.ErrorMessage ?? $"Failed to load connector '{Name}'";
                return;
            }

            _connector = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task Pause()
    {
        await RunConnectorActionAsync(() => AdminClient.PauseConnectorAsync(Name), reloadAfter: true, failureMessage: $"Failed to pause connector '{Name}'");
    }

    private async Task Resume()
    {
        await RunConnectorActionAsync(() => AdminClient.ResumeConnectorAsync(Name), reloadAfter: true, failureMessage: $"Failed to resume connector '{Name}'");
    }

    private async Task Restart()
    {
        await RunConnectorActionAsync(() => AdminClient.RestartConnectorAsync(Name), reloadAfter: true, failureMessage: $"Failed to restart connector '{Name}'");
    }

    private async Task Delete()
    {
        var deleted = await RunConnectorActionAsync(() => AdminClient.DeleteConnectorAsync(Name), reloadAfter: false, failureMessage: $"Failed to delete connector '{Name}'");
        if (deleted)
            Nav.NavigateTo("/connectors");
    }

    private async Task<bool> RunConnectorActionAsync(Func<Task<TheTechIdea.Beep.StreamandEvents.Admin.OperationResult<bool>>> action, bool reloadAfter, string failureMessage)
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

            if (reloadAfter)
                await LoadConnectorAsync();

            return true;
        }
        finally
        {
            _isWorking = false;
        }
    }

    private static Color GetStatusColor(string status) => status switch
    {
        "Running" => Color.Success,
        "Paused"  => Color.Warning,
        "Failed"  => Color.Error,
        _         => Color.Default
    };
}
