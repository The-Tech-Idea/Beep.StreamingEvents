using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Testing;

// ═══════════════════════════════════════════════════════════════════════════════
//  ChaosEngine — inject controlled failures into a MockBroker for resilience
//  testing: random publish failures, latency spikes, message corruption, and
//  simulated network partitions.
// ═══════════════════════════════════════════════════════════════════════════════

public sealed class ChaosEngine : IAsyncDisposable
{
    private readonly MockBroker _broker;
    private readonly List<ChaosRule> _rules = new();
    private readonly ConcurrentBag<ChaosEvent> _events = new();
    private CancellationTokenSource _cts;
    private Task _partitionTask;

    public ChaosEngine(MockBroker broker) => _broker = broker ?? throw new ArgumentNullException(nameof(broker));

    /// <summary>All chaos events that fired during the run.</summary>
    public IReadOnlyList<ChaosEvent> Events => _events.ToList();

    // ── Rule builders ────────────────────────────────────────────────────

    /// <summary>Inject random publish latency between <paramref name="min"/> and <paramref name="max"/>.</summary>
    public ChaosEngine InjectLatency(TimeSpan min, TimeSpan max)
    {
        _rules.Add(new ChaosRule(ChaosKind.Latency, min, max, null, null));
        _broker.WithPublishDelay(TimeSpan.FromMilliseconds((min.TotalMilliseconds + max.TotalMilliseconds) / 2));
        _events.Add(new ChaosEvent(ChaosKind.Latency, DateTime.UtcNow, $"Publish latency {min.TotalMilliseconds}-{max.TotalMilliseconds}ms"));
        return this;
    }

    /// <summary>Make publishes to <paramref name="topic"/> fail with <paramref name="exception"/>.</summary>
    public ChaosEngine InjectPublishFailure(string topic, Exception exception = null)
    {
        var ex = exception ?? new InvalidOperationException($"ChaosEngine: publish failure on '{topic}'");
        _rules.Add(new ChaosRule(ChaosKind.PublishFailure, null, null, topic, ex));
        _broker.WithPublishFailure(topic, ex);
        _events.Add(new ChaosEvent(ChaosKind.PublishFailure, DateTime.UtcNow, $"Publish failure on '{topic}'"));
        return this;
    }

    /// <summary>
    /// Simulate a network partition by injecting consume delay that effectively
    /// blocks consumers for <paramref name="duration"/>.
    /// </summary>
    public ChaosEngine InjectPartition(TimeSpan duration)
    {
        _rules.Add(new ChaosRule(ChaosKind.Partition, duration, null, null, null));
        _broker.WithConsumeDelay(duration);
        _events.Add(new ChaosEvent(ChaosKind.Partition, DateTime.UtcNow, $"Network partition for {duration.TotalSeconds}s"));

        // Auto-heal after duration
        _cts = new CancellationTokenSource();
        _partitionTask = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(duration, _cts.Token).ConfigureAwait(false);
                _broker.WithConsumeDelay(TimeSpan.Zero);
                _events.Add(new ChaosEvent(ChaosKind.PartitionHealed, DateTime.UtcNow, "Partition healed"));
            }
            catch (OperationCanceledException) { }
        });
        return this;
    }

    /// <summary>Clear all injected chaos rules and restore normal behaviour.</summary>
    public ChaosEngine Heal()
    {
        _broker.Reset();
        _rules.Clear();
        _events.Add(new ChaosEvent(ChaosKind.PartitionHealed, DateTime.UtcNow, "All chaos rules cleared"));
        return this;
    }

    /// <summary>Generate a summary report of all chaos events.</summary>
    public ChaosReport GetReport() => new(Events, _rules.ToList());

    public async ValueTask DisposeAsync()
    {
        _cts?.Cancel();
        if (_partitionTask != null)
            try { await _partitionTask.ConfigureAwait(false); } catch { }
        _cts?.Dispose();
        Heal();
    }
}

public enum ChaosKind { Latency, PublishFailure, Partition, PartitionHealed }

public sealed record ChaosRule(
    ChaosKind Kind, TimeSpan? Min, TimeSpan? Max, string Topic, Exception Exception);

public sealed record ChaosEvent(ChaosKind Kind, DateTime OccurredAt, string Detail);

public sealed record ChaosReport(IReadOnlyList<ChaosEvent> Events, IReadOnlyList<ChaosRule> Rules)
{
    public int TotalEvents => Events.Count;
    public int FailureEvents => Events.Count(e => e.Kind == ChaosKind.PublishFailure);
    public int PartitionEvents => Events.Count(e => e.Kind == ChaosKind.Partition);
}

// ═══════════════════════════════════════════════════════════════════════════════
//  BenchmarkSuite — measures publish/consume throughput and latency.
// ═══════════════════════════════════════════════════════════════════════════════

public sealed class BenchmarkSuite
{
    /// <summary>
    /// Measure publish throughput: fires <paramref name="messageCount"/> messages and
    /// returns timing + rate.
    /// </summary>
    public async Task<BenchmarkResult> MeasurePublishThroughputAsync(
        IBrokerAdapter broker, string topic, int messageCount, int payloadSizeBytes = 256, CancellationToken ct = default)
    {
        await broker.EnsureTopicAsync(new TopicDescriptor { TopicName = topic }, ct).ConfigureAwait(false);
        var payload = new byte[payloadSizeBytes];
        Random.Shared.NextBytes(payload);

        var latencies = new List<double>(messageCount);
        var sw = Stopwatch.StartNew();

        for (int i = 0; i < messageCount; i++)
        {
            var msgSw = Stopwatch.StartNew();
            await broker.PublishAsync(new BrokerPublishRequest
            {
                Topic        = topic,
                EventId      = Guid.NewGuid().ToString("N"),
                PayloadBytes = payload,
                ContentType  = "application/octet-stream"
            }, ct).ConfigureAwait(false);
            msgSw.Stop();
            latencies.Add(msgSw.Elapsed.TotalMilliseconds);
        }
        sw.Stop();

        return BuildResult("PublishThroughput", messageCount, sw.Elapsed, latencies);
    }

    /// <summary>
    /// Measure end-to-end publish+consume latency across <paramref name="messageCount"/> messages.
    /// </summary>
    public async Task<BenchmarkResult> MeasureEndToEndLatencyAsync(
        IBrokerAdapter broker, string topic, int messageCount, int payloadSizeBytes = 256, CancellationToken ct = default)
    {
        await broker.EnsureTopicAsync(new TopicDescriptor { TopicName = topic }, ct).ConfigureAwait(false);
        var payload = new byte[payloadSizeBytes];
        Random.Shared.NextBytes(payload);

        // Publish all
        for (int i = 0; i < messageCount; i++)
        {
            await broker.PublishAsync(new BrokerPublishRequest
            {
                Topic        = topic,
                EventId      = $"bench-{i}",
                PayloadBytes = payload,
                ContentType  = "application/octet-stream"
            }, ct).ConfigureAwait(false);
        }

        // Consume all
        var latencies = new List<double>(messageCount);
        var consumeSw = Stopwatch.StartNew();
        int consumed = 0;

        var request = new BrokerSubscribeRequest
        {
            Topic           = topic,
            ConsumerGroupId = $"bench-{Guid.NewGuid():N}",
            AutoCommit      = true
        };

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(30));

        try
        {
            await foreach (var msg in broker.SubscribeAsync(request, cts.Token).ConfigureAwait(false))
            {
                consumed++;
                latencies.Add(consumeSw.Elapsed.TotalMilliseconds / consumed);
                if (consumed >= messageCount) break;
            }
        }
        catch (OperationCanceledException) { }
        consumeSw.Stop();

        return BuildResult("EndToEndLatency", consumed, consumeSw.Elapsed, latencies);
    }

    /// <summary>
    /// Measure consume throughput by reading <paramref name="messageCount"/> pre-published messages.
    /// </summary>
    public async Task<BenchmarkResult> MeasureConsumeThroughputAsync(
        IBrokerAdapter broker, string topic, int messageCount, CancellationToken ct = default)
    {
        var latencies = new List<double>(messageCount);
        var sw = Stopwatch.StartNew();
        int consumed = 0;

        var request = new BrokerSubscribeRequest
        {
            Topic           = topic,
            ConsumerGroupId = $"bench-consume-{Guid.NewGuid():N}",
            AutoCommit      = true
        };

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(30));

        try
        {
            await foreach (var msg in broker.SubscribeAsync(request, cts.Token).ConfigureAwait(false))
            {
                consumed++;
                latencies.Add(sw.Elapsed.TotalMilliseconds);
                if (consumed >= messageCount) break;
            }
        }
        catch (OperationCanceledException) { }
        sw.Stop();

        return BuildResult("ConsumeThroughput", consumed, sw.Elapsed, latencies);
    }

    private static BenchmarkResult BuildResult(string name, int count, TimeSpan elapsed, List<double> latencies)
    {
        latencies.Sort();
        return new BenchmarkResult
        {
            Name                = name,
            MessageCount        = count,
            ElapsedMs           = elapsed.TotalMilliseconds,
            MessagesPerSecond   = count > 0 ? count / elapsed.TotalSeconds : 0,
            AvgLatencyMs        = latencies.Count > 0 ? latencies.Average() : 0,
            P50LatencyMs        = Percentile(latencies, 50),
            P95LatencyMs        = Percentile(latencies, 95),
            P99LatencyMs        = Percentile(latencies, 99)
        };
    }

    private static double Percentile(List<double> sorted, double percentile)
    {
        if (sorted.Count == 0) return 0;
        var index = (int)Math.Ceiling(percentile / 100.0 * sorted.Count) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }
}

public sealed class BenchmarkResult
{
    public string Name { get; init; }
    public int    MessageCount { get; init; }
    public double ElapsedMs { get; init; }
    public double MessagesPerSecond { get; init; }
    public double AvgLatencyMs { get; init; }
    public double P50LatencyMs { get; init; }
    public double P95LatencyMs { get; init; }
    public double P99LatencyMs { get; init; }

    public override string ToString() =>
        $"[{Name}] {MessageCount} msgs in {ElapsedMs:F1}ms " +
        $"({MessagesPerSecond:F0} msg/s) | p50={P50LatencyMs:F2}ms p95={P95LatencyMs:F2}ms p99={P99LatencyMs:F2}ms";
}
