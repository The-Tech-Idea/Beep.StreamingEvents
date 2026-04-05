using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Tenant;

public sealed partial class TenantList
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private string _searchTerm = string.Empty;
    private bool _showCreate;
    private TenantDto? _editTenant;
    private TenantDto? _actionTarget;
    private IReadOnlyList<TenantDto> _items = [];
    private bool _isLoading;
    private string? _error;
    private MudMessageBox? _suspendBox;
    private MudMessageBox? _deleteBox;

    protected override async Task OnInitializedAsync()
    {
        await LoadTenantsAsync();
    }

    private async Task LoadTenantsAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetTenantsAsync(page: 1, pageSize: 1000);
            if (!result.IsSuccess || result.Value is null)
            {
                _items = [];
                _error = result.ErrorMessage ?? "Failed to load tenants";
                return;
            }

            _items = result.Value.Items;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private IEnumerable<TenantDto> FilteredTenants =>
        _items.Where(t =>
            string.IsNullOrWhiteSpace(_searchTerm) ||
            t.Name.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase) ||
            t.Namespace.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase));

    private void OpenCreate() { _editTenant = null; _showCreate = true; }
    private void OpenEdit(TenantDto tenant) { _editTenant = tenant; _showCreate = true; }

    private async Task CloseCreateDialog(bool saved)
    {
        _showCreate = false;
        _editTenant = null;
        if (saved)
        {
            Snackbar.Add("Tenant saved.", Severity.Success);
            await LoadTenantsAsync();
        }
    }

    private async Task PromptSuspend(TenantDto tenant)
    {
        _actionTarget = tenant;
        StateHasChanged();
        var result = await _suspendBox!.ShowAsync();
        if (result == true)
        {
            var suspendResult = await AdminClient.SuspendTenantAsync(tenant.TenantId, "Suspended from tenant management page");
            if (suspendResult.IsSuccess)
            {
                Snackbar.Add($"{tenant.Name} suspended.", Severity.Warning);
                await LoadTenantsAsync();
            }
            else
            {
                _error = suspendResult.ErrorMessage ?? $"Failed to suspend tenant '{tenant.Name}'";
            }
        }
        _actionTarget = null;
    }

    private async Task ResumeTenant(TenantDto tenant)
    {
        var result = await AdminClient.ActivateTenantAsync(tenant.TenantId);
        if (result.IsSuccess)
        {
            Snackbar.Add($"{tenant.Name} resumed.", Severity.Success);
            await LoadTenantsAsync();
        }
        else
        {
            _error = result.ErrorMessage ?? $"Failed to resume tenant '{tenant.Name}'";
        }
    }

    private async Task PromptDelete(TenantDto tenant)
    {
        _actionTarget = tenant;
        StateHasChanged();
        var result = await _deleteBox!.ShowAsync();
        if (result == true)
        {
            var deleteResult = await AdminClient.DeleteTenantAsync(tenant.TenantId);
            if (deleteResult.IsSuccess)
            {
                Snackbar.Add($"{tenant.Name} deleted.", Severity.Warning);
                await LoadTenantsAsync();
            }
            else
            {
                _error = deleteResult.ErrorMessage ?? $"Failed to delete tenant '{tenant.Name}'";
            }
        }
        _actionTarget = null;
    }

    private static MudBlazor.Color StatusColor(bool isActive) =>
        isActive ? MudBlazor.Color.Success : MudBlazor.Color.Warning;

    private static MudBlazor.Color ThroughputColor(double pct) =>
        pct >= 90 ? MudBlazor.Color.Error :
        pct >= 70 ? MudBlazor.Color.Warning :
        MudBlazor.Color.Success;

    private static string FormatBytes(long bytes) =>
        bytes >= 1_048_576 ? $"{bytes / 1_048_576.0:F1} MB/s" :
        bytes >= 1_024     ? $"{bytes / 1_024.0:F1} KB/s" :
        $"{bytes} B/s";
}
