using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    // ── Rate Limits ─────────────────────────────────────────────────────────

    public Task<OperationResult<RateLimitConfigDto>> GetRateLimitAsync(string clientId, string topic, CancellationToken ct = default)
        => GetAsync<RateLimitConfigDto>($"/api/v1/rate-limits/{Uri.EscapeDataString(clientId)}/{Uri.EscapeDataString(topic)}", ct);

    public Task<OperationResult<RateLimitConfigDto>> SetRateLimitAsync(SetRateLimitViewModel vm, CancellationToken ct = default)
        => PostAsync<SetRateLimitViewModel, RateLimitConfigDto>("/api/v1/rate-limits", vm, ct);

    public Task<OperationResult<bool>> RemoveRateLimitAsync(string clientId, string topic, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/rate-limits/{Uri.EscapeDataString(clientId)}/{Uri.EscapeDataString(topic)}", ct);

    // ── Quotas ──────────────────────────────────────────────────────────────

    public Task<OperationResult<TenantQuotaDto>> GetTenantQuotaAsync(string tenantId, CancellationToken ct = default)
        => GetAsync<TenantQuotaDto>($"/api/v1/quotas/{Uri.EscapeDataString(tenantId)}", ct);

    public Task<OperationResult<TenantQuotaDto>> SetTenantQuotaAsync(SetTenantQuotaViewModel vm, CancellationToken ct = default)
        => PostAsync<SetTenantQuotaViewModel, TenantQuotaDto>("/api/v1/quotas", vm, ct);

    public Task<OperationResult<TenantUsageDto>> GetTenantUsageAsync(string tenantId, CancellationToken ct = default)
        => GetAsync<TenantUsageDto>($"/api/v1/quotas/{Uri.EscapeDataString(tenantId)}/usage", ct);

    // ── Scheduling ──────────────────────────────────────────────────────────

    public Task<OperationResult<IReadOnlyList<ScheduledMessageDto>>> ListScheduledMessagesAsync(string topic, CancellationToken ct = default)
        => GetAsync<IReadOnlyList<ScheduledMessageDto>>($"/api/v1/scheduling/{Uri.EscapeDataString(topic)}", ct);

    public Task<OperationResult<bool>> CancelScheduledMessageAsync(string scheduleId, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/scheduling/{Uri.EscapeDataString(scheduleId)}", ct);
}
