using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // _alertManager field and SetAlertManager() are declared in StreamingAdminService.Observability.cs

    // WARNING (R3-P3-03 G4): Alert evaluation relies on IStreamRuntimeReadModel counters.
    // The SLO profile hooks in EventStreamingCoordinator (GetCurrentLag, etc.) return 0
    // by default, so EvaluateAlerts will never fire unless overridden. Alerts are not yet
    // tied to dynamic SLO thresholds — see R3-P2-04 for SLO binding backlog.

    public async Task<OperationResult<IReadOnlyList<AlertRuleDto>>> GetAlertRulesAsync(
        CancellationToken ct = default)
    {
        if (_alertAdministrationFacade is not null)
        {
            var result = await _alertAdministrationFacade.GetRulesAsync(ct).ConfigureAwait(false);
            return MapAlertResult(result);
        }

        if (_alertManager is null)
            return OperationResult<IReadOnlyList<AlertRuleDto>>.Fail("Alert manager not configured.", 501);

        var rules = await _alertManager.GetRulesAsync(ct).ConfigureAwait(false);
        return OperationResult<IReadOnlyList<AlertRuleDto>>.Ok(rules);
    }

    public async Task<OperationResult<AlertRuleDto>> CreateAlertRuleAsync(
        AlertRuleCreateViewModel vm, CancellationToken ct = default)
    {
        if (_alertAdministrationFacade is not null)
        {
            var result = await _alertAdministrationFacade.CreateRuleAsync(
                new CreateAlertRuleRequest(
                    vm.Name,
                    vm.Metric,
                    vm.Operator,
                    vm.Threshold,
                    vm.Duration,
                    vm.Severity),
                ct).ConfigureAwait(false);

            return MapAlertResult(result);
        }

        if (_alertManager is null)
            return OperationResult<AlertRuleDto>.Fail("Alert manager not configured.", 501);

        var rule = new AlertRuleDto
        {
            RuleId    = Guid.NewGuid().ToString("N")[..8],
            Name      = vm.Name,
            Metric    = vm.Metric,
            Operator  = vm.Operator,
            Threshold = vm.Threshold,
            Duration  = vm.Duration,
            Severity  = vm.Severity,
            IsMuted   = false,
            LastFired = null,
        };

        await _alertManager.AddRuleAsync(rule, ct).ConfigureAwait(false);
        return OperationResult<AlertRuleDto>.Ok(rule);
    }

    public async Task<OperationResult<AlertRuleDto>> ToggleAlertMuteAsync(
        string ruleId, CancellationToken ct = default)
    {
        if (_alertAdministrationFacade is not null)
        {
            var result = await _alertAdministrationFacade.ToggleMuteAsync(ruleId, ct).ConfigureAwait(false);
            return MapAlertResult(result);
        }

        if (_alertManager is null)
            return OperationResult<AlertRuleDto>.Fail("Alert manager not configured.", 501);

        var toggled = await _alertManager.ToggleMuteAsync(ruleId, ct).ConfigureAwait(false);
        if (toggled is null)
            return OperationResult<AlertRuleDto>.NotFound($"Alert rule '{ruleId}' not found.");

        return OperationResult<AlertRuleDto>.Ok(toggled);
    }

    private static OperationResult<T> MapAlertResult<T>(OperatorActionResult<T> result)
    {
        if (result.IsSuccess)
            return OperationResult<T>.Ok(result.Value!);

        if (result.ErrorCategory == OperatorErrorCategory.NotFound)
            return OperationResult<T>.NotFound(BuildAlertErrorMessage(result));

        var statusCode = result.ErrorCategory switch
        {
            OperatorErrorCategory.Validation => 400,
            OperatorErrorCategory.Conflict   => 409,
            OperatorErrorCategory.Unsupported => 501,
            OperatorErrorCategory.Cancelled  => 400,
            _ => 500,
        };

        return OperationResult<T>.Fail(BuildAlertErrorMessage(result), statusCode);
    }

    private static string BuildAlertErrorMessage<T>(OperatorActionResult<T> result)
    {
        if (!string.IsNullOrWhiteSpace(result.Detail))
            return result.Detail;

        if (result.ValidationIssues.Count > 0)
        {
            return string.Join(
                "; ",
                result.ValidationIssues.Select(issue => $"{issue.Field}: {issue.Message}"));
        }

        return result.Summary;
    }
}
