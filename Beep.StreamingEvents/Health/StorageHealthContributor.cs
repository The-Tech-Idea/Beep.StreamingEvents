using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Health;

/// <summary>
/// Reports storage subsystem health by measuring ListTopics latency.
/// Warning: &gt;100 ms. Degraded: timeout after 5 s. Unhealthy: exception thrown.
/// </summary>
/// <remarks>
/// <para><b>Primary source:</b> <see cref="IStreamStorageProvider"/> (canonical Phase 02 storage owner).</para>
/// <para>Uses a short-circuit <see cref="CancellationToken"/> timeout (default 5 s) to prevent
/// the health check from blocking indefinitely under storage pressure. On timeout, returns
/// <see cref="HealthStatus.Warning"/> rather than hanging. (R3-P3-04 G3)</para>
/// </remarks>
public sealed class StorageHealthContributor : IHealthContributor
{
    private const int WarnMs = 100;
    private const int TimeoutMs = 5_000;

    private readonly IStreamStorageProvider? _storage;

    public string Name => "Storage";

    public StorageHealthContributor(IStreamStorageProvider? storage = null)
        => _storage = storage;

    public async Task<HealthCheckResult> CheckAsync(CancellationToken ct = default)
    {
        if (_storage == null)
            return new HealthCheckResult(HealthStatus.Warning, "Storage not configured");
        try
        {
            // R3-P3-04 G3: Apply a short-circuit timeout to prevent transient hangs
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeoutMs);

            var sw     = Stopwatch.StartNew();
            var topics = await _storage.ListTopicsAsync(timeoutCts.Token).ConfigureAwait(false);
            sw.Stop();

            var ms     = sw.ElapsedMilliseconds;
            var status = ms > WarnMs ? HealthStatus.Warning : HealthStatus.Healthy;
            var detail = $"ping {ms} ms, {topics.Count} topic{(topics.Count == 1 ? "" : "s")} listed";

            return new HealthCheckResult(status, detail);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Timeout hit (not external cancellation) — storage is slow but not necessarily dead
            return new HealthCheckResult(HealthStatus.Warning, $"Storage ping timed out after {TimeoutMs} ms");
        }
        catch (Exception ex)
        {
            return new HealthCheckResult(HealthStatus.Unhealthy, $"Storage error: {ex.Message}");
        }
    }
}
