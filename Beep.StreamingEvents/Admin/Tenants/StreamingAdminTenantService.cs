using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Tenants;

public sealed class StreamingAdminTenantService : IStreamingAdminTenantService
{
    private readonly ITenantStreamRegistry _tenantRegistry;
    private readonly ILogger<StreamingAdminService> _logger;
    private TenantLifecycleService? _tenantLifecycle;

    public StreamingAdminTenantService(
        ITenantStreamRegistry tenantRegistry,
        ILogger<StreamingAdminService> logger)
    {
        ArgumentNullException.ThrowIfNull(tenantRegistry);
        ArgumentNullException.ThrowIfNull(logger);

        _tenantRegistry = tenantRegistry;
        _logger = logger;
    }

    public bool HasLifecycleService => _tenantLifecycle is not null;

    public void SetTenantLifecycleService(TenantLifecycleService service)
        => _tenantLifecycle = service ?? throw new ArgumentNullException(nameof(service));

    public async Task<OperationResult<PagedResult<TenantDto>>> GetTenantsAsync(
        PaginationRequest pagination,
        CancellationToken ct = default)
    {
        try
        {
            List<TenantDto> dtos;

            if (_tenantLifecycle != null)
            {
                dtos = _tenantLifecycle.GetAll()
                    .Select(MapRecord)
                    .ToList();
            }
            else
            {
                var tenants = await _tenantRegistry.ListActiveAsync(ct).ConfigureAwait(false);
                dtos = tenants.Select(MapTenant).ToList();
            }

            var paged = dtos.Skip(pagination.Skip).Take(pagination.PageSize).ToList();
            return OperationResult<PagedResult<TenantDto>>.Ok(
                PagedResult<TenantDto>.From(paged, dtos.Count, pagination.Page, pagination.PageSize));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list tenants");
            return OperationResult<PagedResult<TenantDto>>.Fail(
                $"Failed to retrieve tenants: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<TenantDto>> GetTenantDetailAsync(
        string tenantId,
        CancellationToken ct = default)
    {
        try
        {
            if (_tenantLifecycle != null)
            {
                var record = _tenantLifecycle.Get(tenantId);
                if (record is null)
                    return OperationResult<TenantDto>.NotFound($"Tenant '{tenantId}' not found");

                return OperationResult<TenantDto>.Ok(MapRecord(record));
            }

            var ctx = await _tenantRegistry.GetAsync(tenantId, ct).ConfigureAwait(false);
            if (ctx is null)
                return OperationResult<TenantDto>.NotFound($"Tenant '{tenantId}' not found");

            return OperationResult<TenantDto>.Ok(MapTenant(ctx));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get detail for tenant {TenantId}", tenantId);
            return OperationResult<TenantDto>.Fail(
                $"Failed to retrieve tenant: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<TenantDto>> CreateTenantAsync(
        TenantCreateViewModel vm,
        CancellationToken ct = default)
    {
        try
        {
            if (_tenantLifecycle != null)
            {
                var ok = await _tenantLifecycle.RegisterAsync(
                    vm.TenantId,
                    vm.Name,
                    "Standard",
                    ct).ConfigureAwait(false);

                if (!ok)
                    return OperationResult<TenantDto>.Fail(
                        $"Tenant '{vm.TenantId}' already exists", 409);

                var record = _tenantLifecycle.Get(vm.TenantId)!;
                return OperationResult<TenantDto>.Ok(MapRecord(record));
            }

            var context = new TenantStreamContext
            {
                TenantId = vm.TenantId,
                TenantName = vm.Name,
                IsActive = true,
                CreatedAt = DateTimeOffset.UtcNow,
            };

            await _tenantRegistry.RegisterAsync(context, ct).ConfigureAwait(false);
            return OperationResult<TenantDto>.Ok(MapTenant(context));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create tenant {TenantId}", vm.TenantId);
            return OperationResult<TenantDto>.Fail(
                $"Failed to create tenant: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<TenantDto>> UpdateTenantAsync(
        string tenantId,
        TenantCreateViewModel vm,
        CancellationToken ct = default)
    {
        try
        {
            var existing = await _tenantRegistry.GetAsync(tenantId, ct).ConfigureAwait(false);
            if (existing is null)
                return OperationResult<TenantDto>.NotFound($"Tenant '{tenantId}' not found");

            var updated = new TenantStreamContext
            {
                TenantId = existing.TenantId,
                TenantName = vm.Name,
                IsActive = existing.IsActive,
                CreatedAt = existing.CreatedAt,
                SuspendedAt = existing.SuspendedAt,
                SuspensionReason = existing.SuspensionReason,
            };

            await _tenantRegistry.RegisterAsync(updated, ct).ConfigureAwait(false);
            return OperationResult<TenantDto>.Ok(MapTenant(updated));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update tenant {TenantId}", tenantId);
            return OperationResult<TenantDto>.Fail(
                $"Failed to update tenant: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> DeleteTenantAsync(
        string tenantId,
        CancellationToken ct = default)
    {
        try
        {
            if (_tenantLifecycle != null)
            {
                var ok = await _tenantLifecycle.RetireAsync(tenantId, ct: ct).ConfigureAwait(false);
                if (!ok)
                    return OperationResult<bool>.NotFound($"Tenant '{tenantId}' not found");

                return OperationResult<bool>.Ok(true);
            }

            await _tenantRegistry.RetireAsync(tenantId, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete tenant {TenantId}", tenantId);
            return OperationResult<bool>.Fail(
                $"Failed to delete tenant: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> SuspendTenantAsync(
        string tenantId,
        string reason,
        CancellationToken ct = default)
    {
        try
        {
            if (_tenantLifecycle is null)
                return OperationResult<bool>.Fail("TenantLifecycleService is not configured", 501);

            var ok = await _tenantLifecycle.SuspendAsync(tenantId, reason, ct).ConfigureAwait(false);
            if (!ok)
                return OperationResult<bool>.NotFound($"Tenant '{tenantId}' not found");

            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to suspend tenant {TenantId}", tenantId);
            return OperationResult<bool>.Fail($"Failed to suspend tenant: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> ActivateTenantAsync(
        string tenantId,
        CancellationToken ct = default)
    {
        try
        {
            if (_tenantLifecycle is null)
                return OperationResult<bool>.Fail("TenantLifecycleService is not configured", 501);

            var ok = await _tenantLifecycle.ActivateAsync(tenantId, ct).ConfigureAwait(false);
            if (!ok)
                return OperationResult<bool>.NotFound($"Tenant '{tenantId}' not found");

            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to activate tenant {TenantId}", tenantId);
            return OperationResult<bool>.Fail($"Failed to activate tenant: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> RetireTenantAsync(
        string tenantId,
        Action<int, string?>? stepCallback = null,
        CancellationToken ct = default)
    {
        try
        {
            if (_tenantLifecycle is null)
                return OperationResult<bool>.Fail("TenantLifecycleService is not configured", 501);

            var ok = await _tenantLifecycle.RetireAsync(tenantId, stepCallback, ct).ConfigureAwait(false);
            if (!ok)
                return OperationResult<bool>.NotFound($"Tenant '{tenantId}' not found");

            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retire tenant {TenantId}", tenantId);
            return OperationResult<bool>.Fail($"Failed to retire tenant: {ex.Message}", 500);
        }
    }

    public async IAsyncEnumerable<TenantStreamEvent> StreamTenantEventsAsync(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (_tenantLifecycle is null)
            yield break;

        await foreach (var evt in _tenantLifecycle.StreamEventsAsync(ct).ConfigureAwait(false))
            yield return evt;
    }

    private static TenantDto MapTenant(TenantStreamContext ctx) => new()
    {
        TenantId = ctx.TenantId,
        Name = ctx.TenantName ?? ctx.TenantId,
        Namespace = $"tenant.{ctx.TenantId}.",
        IsActive = ctx.IsActive,
    };

    private static TenantDto MapRecord(TenantRecord record) => new()
    {
        TenantId = record.TenantId,
        Name = record.TenantName,
        Namespace = $"tenant.{record.TenantId}.",
        IsActive = record.Status == "Active",
        Status = record.Status,
        Tier = record.Tier,
        RegisteredAt = record.RegisteredAt,
        SuspendedAt = record.SuspendedAt,
        SuspensionReason = record.SuspensionReason,
        Quota = record.Quota,
    };
}