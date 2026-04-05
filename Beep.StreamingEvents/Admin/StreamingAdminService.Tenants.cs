using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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

    public async Task<OperationResult<PagedResult<TenantDto>>> GetTenantsAsync(
        PaginationRequest pagination, CancellationToken ct = default)
        => await _tenantService.GetTenantsAsync(pagination, ct).ConfigureAwait(false);

    public async Task<OperationResult<TenantDto>> GetTenantDetailAsync(
        string tenantId, CancellationToken ct = default)
        => await _tenantService.GetTenantDetailAsync(tenantId, ct).ConfigureAwait(false);

    public async Task<OperationResult<TenantDto>> CreateTenantAsync(
        TenantCreateViewModel vm, CancellationToken ct = default)
        => await _tenantService.CreateTenantAsync(vm, ct).ConfigureAwait(false);

    public async Task<OperationResult<TenantDto>> UpdateTenantAsync(
        string tenantId, TenantCreateViewModel vm, CancellationToken ct = default)
        => await _tenantService.UpdateTenantAsync(tenantId, vm, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> DeleteTenantAsync(
        string tenantId, CancellationToken ct = default)
        => await _tenantService.DeleteTenantAsync(tenantId, ct).ConfigureAwait(false);

    // ── Lifecycle operations ─────────────────────────────────────────────────

    public async Task<OperationResult<bool>> SuspendTenantAsync(
        string tenantId, string reason, CancellationToken ct = default)
        => await _tenantService.SuspendTenantAsync(tenantId, reason, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> ActivateTenantAsync(
        string tenantId, CancellationToken ct = default)
        => await _tenantService.ActivateTenantAsync(tenantId, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> RetireTenantAsync(
        string tenantId, Action<int, string?>? stepCallback = null, CancellationToken ct = default)
        => await _tenantService.RetireTenantAsync(tenantId, stepCallback, ct).ConfigureAwait(false);

    public async IAsyncEnumerable<TenantStreamEvent> StreamTenantEventsAsync(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var evt in _tenantService.StreamTenantEventsAsync(ct).ConfigureAwait(false))
            yield return evt;
    }
}
