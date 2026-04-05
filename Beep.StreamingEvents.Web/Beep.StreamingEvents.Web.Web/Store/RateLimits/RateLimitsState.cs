using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.RateLimits;

[FeatureState]
public sealed record RateLimitsState
{
    public bool                              IsLoading        { get; init; }
    public string?                           Error            { get; init; }
    public RateLimitConfigDto?               SelectedLimit    { get; init; }
    public TenantQuotaDto?                   SelectedQuota    { get; init; }
    public TenantUsageDto?                   SelectedUsage    { get; init; }
    public IReadOnlyList<ScheduledMessageDto>? ScheduledMessages { get; init; }
}
