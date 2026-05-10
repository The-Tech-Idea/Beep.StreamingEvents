using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Beep.StreamingEvents.Web.Web.Services.PageServices;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Tenant;

public sealed partial class TenantList
{
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Tenants();

    [Inject] private IStreamingAdminClient AdminClient   { get; set; } = default!;
    [Inject] private ISnackbar             Snackbar      { get; set; } = default!;
    [Inject] private IExportPageService    ExportService { get; set; } = default!;

    private static readonly IReadOnlyList<TableExportColumn<TenantDto>> _tenantExportColumns =
        TenantColumnRegistry.Columns;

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
        await LoadTenantsAsync().ConfigureAwait(false);
    }

    private async Task LoadTenantsAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetTenantsAsync(page: 1, pageSize: 1000).ConfigureAwait(false);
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

    private IReadOnlyList<TenantDto> FilteredTenants =>
        _items.Where(t =>
                string.IsNullOrWhiteSpace(_searchTerm) ||
                t.Name.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase) ||
                t.Namespace.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase))
            .ToList();
    private int ActiveTenantCount => FilteredTenants.Count(tenant => tenant.IsActive);
    private int SuspendedTenantCount => FilteredTenants.Count(tenant => !tenant.IsActive);
    private int TotalAssignedTopicCount => FilteredTenants.Sum(tenant => tenant.AssignedTopicCount);

    private void OpenCreate() { _editTenant = null; _showCreate = true; }
    private void OpenEdit(TenantDto tenant) { _editTenant = tenant; _showCreate = true; }

    private async Task CloseCreateDialog(bool saved)
    {
        _showCreate = false;
        _editTenant = null;
        if (saved)
        {
            Snackbar.Add("Tenant saved.", Severity.Success);
            await LoadTenantsAsync().ConfigureAwait(false);
        }
    }

    private async Task PromptSuspend(TenantDto tenant)
    {
        _actionTarget = tenant;
        StateHasChanged();
        var result = await _suspendBox!.ShowAsync().ConfigureAwait(false);
        if (result == true)
        {
            var suspendResult = await AdminClient.SuspendTenantAsync(tenant.TenantId, "Suspended from tenant management page").ConfigureAwait(false);
            if (suspendResult.IsSuccess)
            {
                Snackbar.Add($"{tenant.Name} suspended.", Severity.Warning);
                await LoadTenantsAsync().ConfigureAwait(false);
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
        var result = await AdminClient.ActivateTenantAsync(tenant.TenantId).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            Snackbar.Add($"{tenant.Name} resumed.", Severity.Success);
            await LoadTenantsAsync().ConfigureAwait(false);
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
        var result = await _deleteBox!.ShowAsync().ConfigureAwait(false);
        if (result == true)
        {
            var deleteResult = await AdminClient.DeleteTenantAsync(tenant.TenantId).ConfigureAwait(false);
            if (deleteResult.IsSuccess)
            {
                Snackbar.Add($"{tenant.Name} deleted.", Severity.Warning);
                await LoadTenantsAsync().ConfigureAwait(false);
            }
            else
            {
                _error = deleteResult.ErrorMessage ?? $"Failed to delete tenant '{tenant.Name}'";
            }
        }
        _actionTarget = null;
    }

    private Task ExportTenantsCsvAsync()
    {
        var items = FilteredTenants;
        if (items.Count == 0) { Snackbar.Add("No tenants match the current filter.", Severity.Info); return Task.CompletedTask; }
        return ExportService.ExportAsync(
            "tenants", "csv", "text/csv",
            items, t => TableExportHelpers.ToCsv(t, _tenantExportColumns),
            $"Exported {items.Count} filtered tenant(s) as CSV.",
            () => InvokeAsync(StateHasChanged));
    }

    private Task ExportTenantsJsonAsync()
    {
        var items = FilteredTenants;
        if (items.Count == 0) { Snackbar.Add("No tenants match the current filter.", Severity.Info); return Task.CompletedTask; }
        return ExportService.ExportAsync(
            "tenants", "json", "application/json",
            items, t => TableExportHelpers.ToJson(t, _tenantExportColumns),
            $"Exported {items.Count} filtered tenant(s) as JSON.",
            () => InvokeAsync(StateHasChanged));
    }

    private static MudBlazor.Color StatusColor(bool isActive) =>
        isActive ? MudBlazor.Color.Success : MudBlazor.Color.Warning;

    private static string GetStatusText(TenantDto tenant) =>
        string.IsNullOrWhiteSpace(tenant.Status)
            ? tenant.IsActive ? "Active" : "Suspended"
            : tenant.Status;

    private static MudBlazor.Color ThroughputColor(double pct) =>
        pct >= 90 ? MudBlazor.Color.Error :
        pct >= 70 ? MudBlazor.Color.Warning :
        MudBlazor.Color.Success;

    private static string FormatTimestamp(DateTimeOffset? timestamp) =>
        timestamp?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? string.Empty;

    private static string FormatBytes(long bytes) =>
        bytes >= 1_048_576 ? $"{bytes / 1_048_576.0:F1} MB/s" :
        bytes >= 1_024     ? $"{bytes / 1_024.0:F1} KB/s" :
        $"{bytes} B/s";
}
