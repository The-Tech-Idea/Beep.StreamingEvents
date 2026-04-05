using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Threading;

namespace TheTechIdea.Beep.StreamandEvents.GeoReplication;

/// <summary>
/// Tracks per-replication-link metrics: message throughput, error count,
/// data volume, and skipped (loop-detected) messages.
/// </summary>
public sealed class ReplicationMonitor
{
    private static readonly Meter _meter = new("BeepStreaming", "1.0");
    private static readonly Counter<long>   _replicatedCounter =
        _meter.CreateCounter<long>("streaming.geo.replicated",
            description: "Messages successfully replicated across clusters");
    private static readonly Counter<long>   _errorCounter =
        _meter.CreateCounter<long>("streaming.geo.errors",
            description: "Replication errors");
    private static readonly Counter<long>   _skippedCounter =
        _meter.CreateCounter<long>("streaming.geo.skipped",
            description: "Messages skipped due to loop detection");
    private static readonly Histogram<long> _lagHistogram =
        _meter.CreateHistogram<long>("streaming.geo.replication_lag_ms", unit: "ms",
            description: "Replication lag from source timestamp to delivery");

    private readonly ConcurrentDictionary<string, ReplicationLinkMetrics> _metrics
        = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Records a successfully replicated batch for a policy.</summary>
    public void RecordBatch(string policyName, int successCount, int failCount, long bytesReplicated)
    {
        var m = GetOrCreate(policyName);
        m.AddSuccess(successCount);
        m.AddErrors(failCount);
        m.AddBytes(bytesReplicated);

        var tag = new KeyValuePair<string, object?>("policy", policyName);
        if (successCount > 0) _replicatedCounter.Add(successCount, tag);
        if (failCount > 0)    _errorCounter.Add(failCount, tag);
    }

    /// <summary>Records a single error for a policy.</summary>
    public void RecordError(string policyName)
    {
        GetOrCreate(policyName).AddErrors(1);
        _errorCounter.Add(1, new KeyValuePair<string, object?>("policy", policyName));
    }

    /// <summary>Records a skipped (loop-detected) message.</summary>
    public void RecordSkipped(string policyName)
    {
        GetOrCreate(policyName).AddSkipped(1);
        _skippedCounter.Add(1, new KeyValuePair<string, object?>("policy", policyName));
    }

    /// <summary>Updates replication lag for a policy and emits it as an OTel histogram value.</summary>
    public void UpdateLag(string policyName, long lagMs)
    {
        GetOrCreate(policyName).SetLag(lagMs);
        _lagHistogram.Record(lagMs, new KeyValuePair<string, object?>("policy", policyName));
    }

    /// <summary>Gets the current metrics snapshot for a policy.</summary>
    public ReplicationLinkSnapshot? GetSnapshot(string policyName)
        => _metrics.TryGetValue(policyName, out var m) ? m.Snapshot() : null;

    /// <summary>Gets snapshots for all tracked policies.</summary>
    public IReadOnlyList<ReplicationLinkSnapshot> GetAllSnapshots()
        => _metrics.Values.Select(m => m.Snapshot()).ToList();

    /// <summary>Resets metrics for a given policy.</summary>
    public void Reset(string policyName)
        => _metrics.TryRemove(policyName, out _);

    private ReplicationLinkMetrics GetOrCreate(string policyName)
        => _metrics.GetOrAdd(policyName, _ => new ReplicationLinkMetrics(policyName));
}

/// <summary>
/// Thread-safe per-link metrics accumulator.
/// </summary>
internal sealed class ReplicationLinkMetrics
{
    private readonly string _policyName;
    private long _messagesReplicated;
    private long _errors;
    private long _skipped;
    private long _bytesReplicated;
    private long _lastLagMs;
    private readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;

    public ReplicationLinkMetrics(string policyName) => _policyName = policyName;

    public void AddSuccess(int count) => Interlocked.Add(ref _messagesReplicated, count);
    public void AddErrors(int count) => Interlocked.Add(ref _errors, count);
    public void AddSkipped(int count) => Interlocked.Add(ref _skipped, count);
    public void AddBytes(long bytes) => Interlocked.Add(ref _bytesReplicated, bytes);
    public void SetLag(long lagMs) => Interlocked.Exchange(ref _lastLagMs, lagMs);

    public ReplicationLinkSnapshot Snapshot() => new()
    {
        PolicyName = _policyName,
        MessagesReplicated = Interlocked.Read(ref _messagesReplicated),
        Errors = Interlocked.Read(ref _errors),
        Skipped = Interlocked.Read(ref _skipped),
        BytesReplicated = Interlocked.Read(ref _bytesReplicated),
        ReplicationLagMs = Interlocked.Read(ref _lastLagMs),
        StartedAt = _startedAt,
        Uptime = DateTimeOffset.UtcNow - _startedAt
    };
}

/// <summary>
/// Immutable point-in-time snapshot of replication link metrics.
/// </summary>
public sealed record ReplicationLinkSnapshot
{
    public string PolicyName { get; init; } = string.Empty;
    public long MessagesReplicated { get; init; }
    public long Errors { get; init; }
    public long Skipped { get; init; }
    public long BytesReplicated { get; init; }
    public long ReplicationLagMs { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public TimeSpan Uptime { get; init; }

    /// <summary>Messages replicated per second (approximate).</summary>
    public double ThroughputPerSecond =>
        Uptime.TotalSeconds > 0 ? MessagesReplicated / Uptime.TotalSeconds : 0;
}
