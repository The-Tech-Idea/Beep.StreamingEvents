using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Tenants;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    /// <summary>
    /// Sets the optional <see cref="TenantLifecycleService"/> for tenant admin methods.
    /// When set, tenant operations delegate to the lifecycle service instead of the raw registry.
    /// </summary>
    public void SetTenantLifecycleService(TenantLifecycleService service) => _tenantService.SetTenantLifecycleService(service);

    public Task<OperationResult<PagedResult<TenantDto>>> GetTenantsAsync(
        PaginationRequest pagination, CancellationToken ct = default)
        => _tenantService.GetTenantsAsync(pagination, ct);

    public Task<OperationResult<TenantDto>> GetTenantDetailAsync(
        string tenantId, CancellationToken ct = default)
        => _tenantService.GetTenantDetailAsync(tenantId, ct);

    public Task<OperationResult<TenantDto>> CreateTenantAsync(
        TenantCreateViewModel vm, CancellationToken ct = default)
        => _tenantService.CreateTenantAsync(vm, ct);

    public Task<OperationResult<TenantDto>> UpdateTenantAsync(
        string tenantId, TenantCreateViewModel vm, CancellationToken ct = default)
        => _tenantService.UpdateTenantAsync(tenantId, vm, ct);

    public Task<OperationResult<bool>> DeleteTenantAsync(
        string tenantId, CancellationToken ct = default)
        => _tenantService.DeleteTenantAsync(tenantId, ct);

    // ── Lifecycle operations ─────────────────────────────────────────────────

    public Task<OperationResult<bool>> SuspendTenantAsync(
        string tenantId, string reason, CancellationToken ct = default)
        => _tenantService.SuspendTenantAsync(tenantId, reason, ct);

    public Task<OperationResult<bool>> ActivateTenantAsync(
        string tenantId, CancellationToken ct = default)
        => _tenantService.ActivateTenantAsync(tenantId, ct);

    public Task<OperationResult<bool>> RetireTenantAsync(
        string tenantId, Action<int, string?>? stepCallback = null, CancellationToken ct = default)
        => _tenantService.RetireTenantAsync(tenantId, stepCallback, ct);

    public IAsyncEnumerable<TenantStreamEvent> StreamTenantEventsAsync(
        CancellationToken ct = default)
        => _tenantService.StreamTenantEventsAsync(ct);
}
