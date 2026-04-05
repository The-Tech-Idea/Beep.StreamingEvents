using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Store.RateLimits;

// ── Rate Limits ───────────────────────────────────────────────────────────────
public sealed record LoadRateLimitAction(string ClientId, string Topic);
public sealed record LoadRateLimitSuccessAction(RateLimitConfigDto Config);
public sealed record LoadRateLimitFailedAction(string Error);

public sealed record SetRateLimitAction(SetRateLimitViewModel Vm);
public sealed record SetRateLimitSuccessAction(RateLimitConfigDto Config);
public sealed record SetRateLimitFailedAction(string Error);

public sealed record RemoveRateLimitAction(string ClientId, string Topic);
public sealed record RemoveRateLimitSuccessAction;
public sealed record RemoveRateLimitFailedAction(string Error);

// ── Quotas ────────────────────────────────────────────────────────────────────
public sealed record LoadTenantQuotaAction(string TenantId);
public sealed record LoadTenantQuotaSuccessAction(TenantQuotaDto Quota);
public sealed record LoadTenantQuotaFailedAction(string Error);

public sealed record SetTenantQuotaAction(SetTenantQuotaViewModel Vm);
public sealed record SetTenantQuotaSuccessAction(TenantQuotaDto Quota);
public sealed record SetTenantQuotaFailedAction(string Error);

public sealed record LoadTenantUsageAction(string TenantId);
public sealed record LoadTenantUsageSuccessAction(TenantUsageDto Usage);
public sealed record LoadTenantUsageFailedAction(string Error);

// ── Scheduling ────────────────────────────────────────────────────────────────
public sealed record LoadScheduledMessagesAction(string Topic);
public sealed record LoadScheduledMessagesSuccessAction(IReadOnlyList<ScheduledMessageDto> Messages);
public sealed record LoadScheduledMessagesFailedAction(string Error);

public sealed record CancelScheduledMessageAction(string ScheduleId);
public sealed record CancelScheduledMessageSuccessAction(string ScheduleId);
public sealed record CancelScheduledMessageFailedAction(string Error);
