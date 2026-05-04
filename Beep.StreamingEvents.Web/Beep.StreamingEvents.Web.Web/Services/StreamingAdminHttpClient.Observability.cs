using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Constants;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<IReadOnlyList<AdminCapabilityDto>>> GetCapabilitiesAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<AdminCapabilityDto>>($"/{ApiRouteConstants.Observability}/capabilities", ct);

    public Task<OperationResult<MetricHistoryDto>> GetMetricHistoryAsync(MetricHistoryQueryDto query, CancellationToken ct = default)
        => PostAsync<MetricHistoryQueryDto, MetricHistoryDto>($"/{ApiRouteConstants.Observability}/metrics/history", query, ct);
}