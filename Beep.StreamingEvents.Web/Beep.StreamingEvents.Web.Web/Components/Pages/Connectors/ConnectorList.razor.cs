using Microsoft.AspNetCore.Components;
using MudBlazor;
using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Connectors;

public partial class ConnectorList
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private IReadOnlyList<ConnectorSummaryDto> _items = [];
    private bool _isLoading;
    private string? _error;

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
            await LoadConnectorsAsync();
    }

    private void ViewDetail(ConnectorSummaryDto item)
        => Nav.NavigateTo($"/connectors/{Uri.EscapeDataString(item.Name)}");

    private async Task Pause(string name)
    {
        var result = await AdminClient.PauseConnectorAsync(name);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? $"Failed to pause connector '{name}'";
            return;
        }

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

        await LoadConnectorsAsync();
    }

    private async Task Delete(string name)
    {
        var result = await AdminClient.DeleteConnectorAsync(name);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? $"Failed to delete connector '{name}'";
            return;
        }

        await LoadConnectorsAsync();
    }

    private static Color GetStatusColor(string status) => status switch
    {
        "Running" => Color.Success,
        "Paused"  => Color.Warning,
        "Failed"  => Color.Error,
        _         => Color.Default
    };
}
