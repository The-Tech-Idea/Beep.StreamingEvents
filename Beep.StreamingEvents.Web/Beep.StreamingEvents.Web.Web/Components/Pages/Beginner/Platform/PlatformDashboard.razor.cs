using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.Platform;

public partial class PlatformDashboard : ComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private int _connectorCount;
    private int _functionCount;
    private int _replicationCount;
    private bool _loading = true;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            Task[] tasks =
            [
                LoadConnectorCountAsync(),
                LoadFunctionCountAsync(),
                LoadReplicationCountAsync()
            ];
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch
        {
        }
        finally
        {
            _loading = false;
        }
    }

    private async Task LoadConnectorCountAsync()
    {
        try
        {
            var result = await AdminClient.ListConnectorsAsync().ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
                _connectorCount = result.Value.Count;
        }
        catch
        {
        }
    }

    private async Task LoadFunctionCountAsync()
    {
        try
        {
            var result = await AdminClient.ListFunctionsAsync().ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
                _functionCount = result.Value.Count;
        }
        catch
        {
        }
    }

    private async Task LoadReplicationCountAsync()
    {
        try
        {
            var result = await AdminClient.ListReplicationPoliciesAsync().ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
                _replicationCount = result.Value.Count;
        }
        catch
        {
        }
    }

    private async Task OpenAdvancedAsync(string route)
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(route);
    }
}