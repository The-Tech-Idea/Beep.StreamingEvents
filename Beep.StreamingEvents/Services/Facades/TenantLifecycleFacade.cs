using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

public sealed class TenantLifecycleFacade : ITenantLifecycleFacade
{
    private const int RetireStepCount = 5;
    private readonly TenantLifecycleService _service;

    public TenantLifecycleFacade(TenantLifecycleService service)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
    }

    public async Task<OperatorActionResult<TenantRecord>> RegisterAsync(
        TenantRegistrationRequest request,
        CancellationToken ct = default)
    {
        var tenantId = NormalizeValue(request.TenantId);
        var tenantName = NormalizeValue(request.TenantName) ?? tenantId;
        var tier = NormalizeTier(request.Tier);
        var validationIssues = new List<OperatorValidationIssue>();

        if (string.IsNullOrWhiteSpace(tenantId))
            validationIssues.Add(new OperatorValidationIssue(nameof(request.TenantId), "Tenant ID is required."));

        if (tier is null)
        {
            validationIssues.Add(new OperatorValidationIssue(
                nameof(request.Tier),
                "Tier must be one of Free, Standard, or Premium."));
        }

        if (validationIssues.Count > 0)
            return OperatorActionResult<TenantRecord>.ValidationFailed(
                "Tenant registration request is invalid.",
                validationIssues.ToArray());

        try
        {
            var created = await _service.RegisterAsync(tenantId!, tenantName, tier!, ct).ConfigureAwait(false);
            if (!created)
                return OperatorActionResult<TenantRecord>.Conflict($"Tenant '{tenantId}' already exists.");

            var record = _service.Get(tenantId!)!;
            return OperatorActionResult<TenantRecord>.Success(
                record,
                $"Registered tenant '{tenantId}'.");
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<TenantRecord>.Cancelled(
                $"Tenant registration for '{tenantId}' was cancelled.");
        }
        catch (Exception ex)
        {
            return OperatorActionResult<TenantRecord>.Unexpected(
                $"Failed to register tenant '{tenantId}'.",
                ex.Message);
        }
    }

    public async Task<OperatorActionResult<TenantRecord>> SuspendAsync(
        TenantSuspensionRequest request,
        CancellationToken ct = default)
    {
        var tenantId = NormalizeValue(request.TenantId);
        var reason = NormalizeValue(request.Reason);
        var validationIssues = new List<OperatorValidationIssue>();

        if (string.IsNullOrWhiteSpace(tenantId))
            validationIssues.Add(new OperatorValidationIssue(nameof(request.TenantId), "Tenant ID is required."));

        if (string.IsNullOrWhiteSpace(reason))
            validationIssues.Add(new OperatorValidationIssue(nameof(request.Reason), "Suspension reason is required."));

        if (validationIssues.Count > 0)
            return OperatorActionResult<TenantRecord>.ValidationFailed(
                "Tenant suspension request is invalid.",
                validationIssues.ToArray());

        var existing = _service.Get(tenantId!);
        if (existing is null)
            return OperatorActionResult<TenantRecord>.NotFound($"Tenant '{tenantId}' was not found.");

        if (string.Equals(existing.Status, "Retired", StringComparison.OrdinalIgnoreCase))
            return OperatorActionResult<TenantRecord>.Conflict(
                $"Tenant '{tenantId}' is retired and cannot be suspended.");

        if (string.Equals(existing.Status, "Suspended", StringComparison.OrdinalIgnoreCase))
            return OperatorActionResult<TenantRecord>.Success(
                existing,
                $"Tenant '{tenantId}' is already suspended.",
                isNoOp: true);

        try
        {
            await _service.SuspendAsync(tenantId!, reason!, ct).ConfigureAwait(false);
            var record = _service.Get(tenantId!)!;
            return OperatorActionResult<TenantRecord>.Success(
                record,
                $"Suspended tenant '{tenantId}'.");
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<TenantRecord>.Cancelled(
                $"Tenant suspension for '{tenantId}' was cancelled.");
        }
        catch (Exception ex)
        {
            return OperatorActionResult<TenantRecord>.Unexpected(
                $"Failed to suspend tenant '{tenantId}'.",
                ex.Message);
        }
    }

    public async Task<OperatorActionResult<TenantRecord>> ActivateAsync(
        string tenantId,
        CancellationToken ct = default)
    {
        tenantId = NormalizeValue(tenantId) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            return OperatorActionResult<TenantRecord>.ValidationFailed(
                "Tenant activation request is invalid.",
                new OperatorValidationIssue(nameof(tenantId), "Tenant ID is required."));
        }

        var existing = _service.Get(tenantId);
        if (existing is null)
            return OperatorActionResult<TenantRecord>.NotFound($"Tenant '{tenantId}' was not found.");

        if (string.Equals(existing.Status, "Retired", StringComparison.OrdinalIgnoreCase))
            return OperatorActionResult<TenantRecord>.Conflict(
                $"Tenant '{tenantId}' is retired and cannot be activated.");

        if (string.Equals(existing.Status, "Active", StringComparison.OrdinalIgnoreCase))
            return OperatorActionResult<TenantRecord>.Success(
                existing,
                $"Tenant '{tenantId}' is already active.",
                isNoOp: true);

        try
        {
            await _service.ActivateAsync(tenantId, ct).ConfigureAwait(false);
            var record = _service.Get(tenantId)!;
            return OperatorActionResult<TenantRecord>.Success(
                record,
                $"Activated tenant '{tenantId}'.");
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<TenantRecord>.Cancelled(
                $"Tenant activation for '{tenantId}' was cancelled.");
        }
        catch (Exception ex)
        {
            return OperatorActionResult<TenantRecord>.Unexpected(
                $"Failed to activate tenant '{tenantId}'.",
                ex.Message);
        }
    }

    public async Task<OperatorActionResult<TenantRecord>> RetireAsync(
        TenantRetirementRequest request,
        IProgress<OperatorProgressUpdate>? progress = null,
        CancellationToken ct = default)
    {
        var tenantId = NormalizeValue(request.TenantId);
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            return OperatorActionResult<TenantRecord>.ValidationFailed(
                "Tenant retire request is invalid.",
                new OperatorValidationIssue(nameof(request.TenantId), "Tenant ID is required."));
        }

        var existing = _service.Get(tenantId!);
        if (existing is null)
            return OperatorActionResult<TenantRecord>.NotFound($"Tenant '{tenantId}' was not found.");

        if (string.Equals(existing.Status, "Retired", StringComparison.OrdinalIgnoreCase))
            return OperatorActionResult<TenantRecord>.Success(
                existing,
                $"Tenant '{tenantId}' is already retired.",
                isNoOp: true);

        void ReportStep(int stepIndex, string? note)
            => progress?.Report(CreateRetirementUpdate(stepIndex, note));

        try
        {
            await _service.RetireAsync(tenantId!, ReportStep, ct).ConfigureAwait(false);
            var record = _service.Get(tenantId!)!;
            return OperatorActionResult<TenantRecord>.Success(
                record,
                $"Retired tenant '{tenantId}'.");
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<TenantRecord>.Cancelled(
                $"Tenant retirement for '{tenantId}' was cancelled.");
        }
        catch (Exception ex)
        {
            return OperatorActionResult<TenantRecord>.Unexpected(
                $"Failed to retire tenant '{tenantId}'.",
                ex.Message);
        }
    }

    private static OperatorProgressUpdate CreateRetirementUpdate(int stepIndex, string? note)
    {
        var message = stepIndex switch
        {
            0 => "Suspending active consumers.",
            1 => string.IsNullOrWhiteSpace(note)
                ? "Draining consumer groups."
                : $"Draining consumer groups ({note}).",
            2 => string.IsNullOrWhiteSpace(note)
                ? "Archiving stream data."
                : $"Archiving stream data ({note}).",
            3 => string.IsNullOrWhiteSpace(note)
                ? "Deleting tenant streams."
                : $"Deleting tenant streams ({note}).",
            4 => "Removing tenant registration.",
            _ => string.IsNullOrWhiteSpace(note) ? "Processing tenant retirement." : note,
        };

        var stage = stepIndex switch
        {
            0 => "suspend-consumers",
            1 => "drain-consumer-groups",
            2 => "archive-stream-data",
            3 => "delete-streams",
            4 => "remove-registration",
            _ => "retire",
        };

        var completedStep = Math.Clamp(stepIndex + 1, 1, RetireStepCount);
        return new OperatorProgressUpdate(
            Operation: "tenant-retire",
            Stage: stage,
            Message: message,
            StepIndex: completedStep,
            StepCount: RetireStepCount,
            Percent: completedStep * 100.0 / RetireStepCount,
            Note: note);
    }

    private static string? NormalizeTier(string? tier)
        => NormalizeValue(tier)?.ToLowerInvariant() switch
        {
            null => "Standard",
            "free" => "Free",
            "standard" => "Standard",
            "premium" => "Premium",
            _ => null,
        };

    private static string? NormalizeValue(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}