using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Pages.Dashboard;
using Beep.StreamingEvents.Web.Web.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Metrics;

/// <summary>
/// Owns the dual-stream history fetch with semaphore-guard, eliminating request
/// pile-up when the API is slow. Moves this concern out of the Overview page.
/// </summary>
public interface IMetricsHistoryService : IAsyncDisposable
{
    bool IsLoading { get; }
    string? Error { get; }
    MetricSeriesDto? MessagesIn { get; }
    MetricSeriesDto? MessagesOut { get; }

    /// <summary>Refresh both series for the given time-range key. No-op if a refresh is already in flight.</summary>
    Task RefreshAsync(string timeRangeKey, CancellationToken ct = default);
}

public sealed class MetricsHistoryService : IMetricsHistoryService
{
    private readonly IStreamingAdminClient _adminClient;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private CancellationTokenSource _cts = new();
    private bool _disposed;

    public bool IsLoading { get; private set; }
    public string? Error { get; private set; }
    public MetricSeriesDto? MessagesIn { get; private set; }
    public MetricSeriesDto? MessagesOut { get; private set; }

    public MetricsHistoryService(IStreamingAdminClient adminClient)
        => _adminClient = adminClient;

    public async Task RefreshAsync(string timeRangeKey, CancellationToken ct = default)
    {
        if (_disposed) return;

        // Skip (don't queue) if a refresh is already in-flight.
        if (!_lock.Wait(0)) return;

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, ct);

        try
        {
            IsLoading = true;
            Error = null;

            var now = DateTimeOffset.UtcNow;
            var inTask = _adminClient.GetMetricHistoryAsync(
                OverviewPageHelpers.BuildHistoryQuery(UiConstants.MetricKeyMessagesIn, timeRangeKey, now),
                linked.Token);
            var outTask = _adminClient.GetMetricHistoryAsync(
                OverviewPageHelpers.BuildHistoryQuery(UiConstants.MetricKeyMessagesOut, timeRangeKey, now),
                linked.Token);

            await Task.WhenAll(inTask, outTask).ConfigureAwait(false);

            var errors = new List<string>(2);

            var inResult = await inTask.ConfigureAwait(false);
            if (inResult.IsSuccess && inResult.Value is not null)
                MessagesIn = OverviewPageHelpers.MapHistorySeries(inResult.Value);
            else
                errors.Add(inResult.ErrorMessage ?? "Unable to load ingress history.");

            var outResult = await outTask.ConfigureAwait(false);
            if (outResult.IsSuccess && outResult.Value is not null)
                MessagesOut = OverviewPageHelpers.MapHistorySeries(outResult.Value);
            else
                errors.Add(outResult.ErrorMessage ?? "Unable to load egress history.");

            Error = errors.Count == 0 ? null : string.Join(" ", errors);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            IsLoading = false;
            _lock.Release();
        }
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed) return ValueTask.CompletedTask;
        _disposed = true;
        _cts.Cancel();
        _cts.Dispose();
        _lock.Dispose();
        return ValueTask.CompletedTask;
    }
}
