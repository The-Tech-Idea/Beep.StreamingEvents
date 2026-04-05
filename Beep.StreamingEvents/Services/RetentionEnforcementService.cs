using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Background service that periodically enforces retention policies across all topics.
/// Call <see cref="RunAsync"/> with a <see cref="CancellationToken"/> to start the enforcement loop.
/// </summary>
public sealed class RetentionEnforcementService
{
    private readonly IStreamStorageProvider _storage;
    private readonly ILogger<RetentionEnforcementService>? _logger;
    private readonly TimeSpan _checkInterval;

    // ── Metrics ───────────────────────────────────────────────────────────
    private long _totalSegmentsDeleted;
    private long _totalBytesFreed;
    private long _totalCyclesRun;

    public long TotalSegmentsDeleted => Interlocked.Read(ref _totalSegmentsDeleted);
    public long TotalBytesFreed => Interlocked.Read(ref _totalBytesFreed);
    public long TotalCyclesRun => Interlocked.Read(ref _totalCyclesRun);

    /// <param name="storage">The storage provider to enforce retention on.</param>
    /// <param name="checkInterval">Interval between enforcement sweeps. Default: 5 minutes.</param>
    /// <param name="logger">Optional logger.</param>
    public RetentionEnforcementService(
        IStreamStorageProvider storage,
        TimeSpan? checkInterval = null,
        ILogger<RetentionEnforcementService>? logger = null)
    {
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _checkInterval = checkInterval ?? TimeSpan.FromMinutes(5);
        _logger = logger;
    }

    /// <summary>
    /// Runs the retention enforcement loop until <paramref name="ct"/> is cancelled.
    /// </summary>
    public async Task RunAsync(CancellationToken ct = default)
    {
        _logger?.LogInformation("RetentionEnforcementService started (interval: {Interval})", _checkInterval);

        using var timer = new PeriodicTimer(_checkInterval);
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            await EnforceOnceAsync(ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Runs a single enforcement cycle across all topics. Safe to call manually.
    /// </summary>
    public async Task EnforceOnceAsync(CancellationToken ct = default)
    {
        Interlocked.Increment(ref _totalCyclesRun);

        IReadOnlyList<string> topics;
        try
        {
            topics = await _storage.ListTopicsAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "RetentionEnforcementService: failed to list topics");
            return;
        }

        foreach (var topic in topics)
        {
            if (ct.IsCancellationRequested) break;

            try
            {
                await _storage.ApplyRetentionAsync(topic, ct).ConfigureAwait(false);
                _logger?.LogDebug("Retention enforced for topic '{Topic}'", topic);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "RetentionEnforcementService: error enforcing topic '{Topic}'", topic);
            }
        }

        _logger?.LogDebug("Retention enforcement cycle completed ({TopicCount} topics)", topics.Count);
    }
}
