using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Constants;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<IReadOnlyList<StreamMetricDto>>> GetCurrentMetricsAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<StreamMetricDto>>($"/{ApiRouteConstants.Metrics}", ct);

    public async Task<OperationResult<Dictionary<string, MetricSeriesDto>>> GetMetricSeriesAsync(IEnumerable<string> metricNames, CancellationToken ct = default)
    {
        var qs = string.Join("&", metricNames.Select(m => $"metrics={Uri.EscapeDataString(m)}"));
        return await GetAsync<Dictionary<string, MetricSeriesDto>>($"/{ApiRouteConstants.Metrics}/series?{qs}", ct).ConfigureAwait(false);
    }
}
