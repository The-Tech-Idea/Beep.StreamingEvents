using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Tenants;

public interface IStreamingAdminTenantService
{
    bool HasLifecycleService { get; }
    void SetTenantLifecycleService(TenantLifecycleService service);
    Task<OperationResult<PagedResult<TenantDto>>> GetTenantsAsync(PaginationRequest pagination, CancellationToken ct = default);
    Task<OperationResult<TenantDto>> GetTenantDetailAsync(string tenantId, CancellationToken ct = default);
    Task<OperationResult<TenantDto>> CreateTenantAsync(TenantCreateViewModel vm, CancellationToken ct = default);
    Task<OperationResult<TenantDto>> UpdateTenantAsync(string tenantId, TenantCreateViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>> DeleteTenantAsync(string tenantId, CancellationToken ct = default);
    Task<OperationResult<bool>> SuspendTenantAsync(string tenantId, string reason, CancellationToken ct = default);
    Task<OperationResult<bool>> ActivateTenantAsync(string tenantId, CancellationToken ct = default);
    Task<OperationResult<bool>> RetireTenantAsync(string tenantId, Action<int, string?>? stepCallback = null, CancellationToken ct = default);
    IAsyncEnumerable<TenantStreamEvent> StreamTenantEventsAsync(CancellationToken ct = default);
}