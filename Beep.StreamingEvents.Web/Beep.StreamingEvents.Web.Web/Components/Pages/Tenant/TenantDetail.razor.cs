using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Tenant;

public sealed partial class TenantDetail
{
    [Parameter] public string TenantId { get; set; } = string.Empty;

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _showEdit;
    private bool _isLoading;
    private string? _error;
    private TenantDto? _tenant;

    private TenantDto? Tenant => _tenant;

    private List<BreadcrumbItem> _breadcrumbs => [
        new("Home",    href: "/",        icon: Icons.Material.Filled.Home),
        new("Tenants", href: "/tenants", icon: Icons.Material.Filled.Groups),
        new(Tenant?.Name ?? TenantId, href: null, disabled: true)
    ];

    protected override async Task OnParametersSetAsync()
    {
        await LoadTenantAsync();
    }

    private async Task LoadTenantAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetTenantDetailAsync(TenantId);
            if (!result.IsSuccess || result.Value is null)
            {
                _tenant = null;
                _error = result.ErrorMessage ?? $"Failed to load tenant '{TenantId}'";
                return;
            }

            _tenant = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void OpenEdit() => _showEdit = true;

    private async Task CloseEdit(bool saved)
    {
        _showEdit = false;
        if (saved)
        {
            Snackbar.Add("Tenant updated.", Severity.Success);
            await LoadTenantAsync();
        }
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
