using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<PagedResult<TenantDto>>> GetTenantsAsync(int page = 1, int pageSize = 25, CancellationToken ct = default)
        => GetAsync<PagedResult<TenantDto>>($"/api/tenants?page={page}&pageSize={pageSize}", ct);

    public Task<OperationResult<TenantDto>> GetTenantDetailAsync(string tenantId, CancellationToken ct = default)
        => GetAsync<TenantDto>($"/api/tenants/{Uri.EscapeDataString(tenantId)}", ct);

    public Task<OperationResult<TenantDto>> CreateTenantAsync(TenantCreateViewModel vm, CancellationToken ct = default)
        => PostAsync<TenantCreateViewModel, TenantDto>("/api/tenants", vm, ct);

    public Task<OperationResult<TenantDto>> UpdateTenantAsync(string tenantId, TenantCreateViewModel vm, CancellationToken ct = default)
        => PutAsync<TenantCreateViewModel, TenantDto>($"/api/tenants/{Uri.EscapeDataString(tenantId)}", vm, ct);

    public Task<OperationResult<bool>> DeleteTenantAsync(string tenantId, CancellationToken ct = default)
        => DeleteAsync($"/api/tenants/{Uri.EscapeDataString(tenantId)}", ct);

    public Task<OperationResult<bool>> SuspendTenantAsync(string tenantId, string reason, CancellationToken ct = default)
        => PatchAsync<object, bool>($"/api/tenants/{Uri.EscapeDataString(tenantId)}/suspend", new { reason }, ct);

    public Task<OperationResult<bool>> ActivateTenantAsync(string tenantId, CancellationToken ct = default)
        => PatchAsync<object, bool>($"/api/tenants/{Uri.EscapeDataString(tenantId)}/activate", new { }, ct);
}
