using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>
/// Facade for managing alert rules and notification channels at the operator level.
/// Supports listing and creating alert rules, muting/unmuting a rule, and registering
/// webhook notification channels — all surfaced via <see cref="OperatorActionResult{T}"/>.
/// </summary>
public interface IAlertAdministrationFacade
{
    Task<OperatorActionResult<IReadOnlyList<AlertRuleDto>>> GetRulesAsync(
        CancellationToken ct = default);

    Task<OperatorActionResult<AlertRuleDto>> CreateRuleAsync(
        CreateAlertRuleRequest request,
        CancellationToken ct = default);

    Task<OperatorActionResult<AlertRuleDto>> ToggleMuteAsync(
        string ruleId,
        CancellationToken ct = default);

    Task<OperatorActionResult<IReadOnlyList<AlertChannelInfo>>> GetChannelsAsync(
        CancellationToken ct = default);

    Task<OperatorActionResult<AlertChannelInfo>> RegisterWebhookChannelAsync(
        RegisterWebhookAlertChannelRequest request,
        CancellationToken ct = default);
}