using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>
/// Facade for tenant lifecycle transitions — register, suspend, activate, and retire.
/// Supports optional progress reporting during multi-step retirement via <see cref="IProgress{T}"/>.
/// All outcomes are wrapped in <see cref="OperatorActionResult{T}"/> for consistent error surfacing.
/// </summary>
public interface ITenantLifecycleFacade
{
    Task<OperatorActionResult<TenantRecord>> RegisterAsync(
        TenantRegistrationRequest request,
        CancellationToken ct = default);

    Task<OperatorActionResult<TenantRecord>> SuspendAsync(
        TenantSuspensionRequest request,
        CancellationToken ct = default);

    Task<OperatorActionResult<TenantRecord>> ActivateAsync(
        string tenantId,
        CancellationToken ct = default);

    Task<OperatorActionResult<TenantRecord>> RetireAsync(
        TenantRetirementRequest request,
        IProgress<OperatorProgressUpdate>? progress = null,
        CancellationToken ct = default);
}