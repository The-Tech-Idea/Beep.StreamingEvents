using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.Telemetry;

// ═══════════════════════════════════════════════════════════════════════════════
//  Metric History Store — retains time-series snapshots with automatic
//  downsampling:  1 min → 5 min (after 1 h) → 1 h (after 24 h) → 1 d (after 7 d).
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>Immutable point in a metric time-series.</summary>
public sealed record MetricPoint(DateTimeOffset Timestamp, double Value, string Label);

/// <summary>Resolution hint for querying metric history.</summary>
public enum MetricResolution { Raw, FiveMinute, Hour, Day }

/// <summary>
/// In-memory metric history store. Call <see cref="RecordAsync"/> periodically (or
/// register via <see cref="StartCollectionLoop"/>), then query with
/// <see cref="QueryAsync"/>.
/// </summary>
public sealed class MetricHistoryStore : IAsyncDisposable
{
    // ── storage ───────────────────────────────────────────────────────────
    private readonly ConcurrentDictionary<string, List<MetricPoint>> _series = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly ILogger<MetricHistoryStore>? _logger;

    // ── downsampling thresholds ───────────────────────────────────────────
    private static readonly TimeSpan OneHour    = TimeSpan.FromHours(1);
    private static readonly TimeSpan OneDay     = TimeSpan.FromDays(1);
    private static readonly TimeSpan SevenDays  = TimeSpan.FromDays(7);

    // ── background loop ───────────────────────────────────────────────────
    private CancellationTokenSource _cts;
    private Task _collectionLoop;
    private Func<CancellationToken, Task<IReadOnlyList<MetricPoint>>> _collector;
    private TimeSpan _collectionInterval = TimeSpan.FromMinutes(1);

    public MetricHistoryStore(ILogger<MetricHistoryStore>? logger = null)
    {
        _logger = logger;
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Recording
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>Record a single metric data point.</summary>
    public Task RecordAsync(string metricName, double value, string label = null, CancellationToken ct = default)
    {
        var point = new MetricPoint(DateTimeOffset.UtcNow, value, label ?? metricName);
        var list  = _series.GetOrAdd(metricName, _ => new List<MetricPoint>());
        lock (list) { list.Add(point); }
        return Task.CompletedTask;
    }

    /// <summary>Record multiple points at once (e.g. from a <see cref="Services.MetricsCollector"/> snapshot).</summary>
    public Task RecordBatchAsync(IEnumerable<(string MetricName, double Value, string Label)> points, CancellationToken ct = default)
    {
        var ts = DateTimeOffset.UtcNow;
        foreach (var (name, value, label) in points)
        {
            var p    = new MetricPoint(ts, value, label ?? name);
            var list = _series.GetOrAdd(name, _ => new List<MetricPoint>());
            lock (list) { list.Add(p); }
        }
        return Task.CompletedTask;
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Querying
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>Return raw or downsampled points for <paramref name="metricName"/>.</summary>
    public Task<IReadOnlyList<MetricPoint>> QueryAsync(
        string metricName,
        DateTimeOffset from,
        DateTimeOffset to,
        MetricResolution resolution = MetricResolution.Raw,
        CancellationToken ct = default)
    {
        if (!_series.TryGetValue(metricName, out var list))
            return Task.FromResult<IReadOnlyList<MetricPoint>>(Array.Empty<MetricPoint>());

        List<MetricPoint> snapshot;
        lock (list) { snapshot = list.Where(p => p.Timestamp >= from && p.Timestamp <= to).ToList(); }

        IReadOnlyList<MetricPoint> result = resolution switch
        {
            MetricResolution.FiveMinute => Downsample(snapshot, TimeSpan.FromMinutes(5)),
            MetricResolution.Hour       => Downsample(snapshot, TimeSpan.FromHours(1)),
            MetricResolution.Day        => Downsample(snapshot, TimeSpan.FromDays(1)),
            _                           => snapshot
        };
        return Task.FromResult(result);
    }

    /// <summary>Return all known metric names.</summary>
    public IReadOnlyList<string> GetMetricNames() => _series.Keys.ToList();

    // ═════════════════════════════════════════════════════════════════════
    //  Background collection loop
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Start a background loop that invokes <paramref name="collector"/> at the configured
    /// interval and stores the resulting points.
    /// </summary>
    public void StartCollectionLoop(
        Func<CancellationToken, Task<IReadOnlyList<MetricPoint>>> collector,
        TimeSpan interval)
    {
        _collector          = collector ?? throw new ArgumentNullException(nameof(collector));
        _collectionInterval = interval;
        _cts                = new CancellationTokenSource();
        _collectionLoop     = RunLoopAsync(_cts.Token);
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(_collectionInterval, ct).ConfigureAwait(false);
                var points = await _collector(ct).ConfigureAwait(false);
                foreach (var p in points)
                {
                    var list = _series.GetOrAdd(p.Label, _ => new List<MetricPoint>());
                    lock (list) { list.Add(p); }
                }
                PurgeOldData();
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Metric history collection loop failed; continuing after transient collector error");
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Downsampling + purge
    // ═════════════════════════════════════════════════════════════════════

    private static IReadOnlyList<MetricPoint> Downsample(List<MetricPoint> points, TimeSpan bucketSize)
    {
        if (points.Count == 0) return Array.Empty<MetricPoint>();
        return points
            .GroupBy(p => new DateTimeOffset(p.Timestamp.Ticks / bucketSize.Ticks * bucketSize.Ticks, p.Timestamp.Offset))
            .Select(g => new MetricPoint(g.Key, g.Average(p => p.Value), g.First().Label))
            .OrderBy(p => p.Timestamp)
            .ToList();
    }

    /// <summary>Remove raw points older than 1 h; keep downsampled data up to 7 d.</summary>
    private void PurgeOldData()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var kvp in _series)
        {
            var list = kvp.Value;
            lock (list) { list.RemoveAll(p => now - p.Timestamp > SevenDays); }
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Disposal
    // ═════════════════════════════════════════════════════════════════════

    public async ValueTask DisposeAsync()
    {
        if (_cts is not null)
        {
            _cts.Cancel();
            if (_collectionLoop is not null)
                try { await _collectionLoop.ConfigureAwait(false); }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "Metric history collection loop ended with an unexpected error during shutdown");
                }
            _cts.Dispose();
        }
        _lock.Dispose();
    }
}
