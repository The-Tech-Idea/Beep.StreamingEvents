using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// A point-in-time snapshot of key stream engine metrics.
/// </summary>
public sealed record MetricsSnapshot(
    string   NodeId,
    DateTime CollectedAt,
    long     TotalMessagesIn,
    long     TotalMessagesOut,
    long     PendingMessages,
    long     StoredBytes,
    int      TopicCount,
    int      ActiveConsumerGroups,
    int      TotalNodes,
    int      HealthyNodes,
    int      FaultedNodes,
    long     OutboxPending,
    long     DlqTotal,
    TimeSpan Uptime
);

/// <summary>
/// Aggregates metrics from all registered sources into a <see cref="MetricsSnapshot"/>.
/// </summary>
public sealed class MetricsCollector : IMetricsCollector
{
    private readonly IBeepStreamCluster?     _cluster;
    private readonly IStreamStorageProvider? _storage;
    private readonly IOutboxStore?           _outbox;
    private readonly IDlqReprocessor?        _dlq;

    public MetricsCollector(
        IBeepStreamCluster?     cluster = null,
        IStreamStorageProvider? storage = null,
        IOutboxStore?           outbox  = null,
        IDlqReprocessor?        dlq     = null)
    {
        _cluster = cluster;
        _storage = storage;
        _outbox  = outbox;
        _dlq     = dlq;
    }

    public async Task<MetricsSnapshot> CollectAsync(CancellationToken ct = default)
    {
        var now    = DateTime.UtcNow;
        var nodeId = _cluster?.ClusterId ?? "local";

        // Cluster health
        long totalIn = 0, totalOut = 0, pending = 0, storedBytes = 0;
        int  totalNodes = 0, healthyNodes = 0, faultedNodes = 0, activeGroups = 0;
        TimeSpan uptime = TimeSpan.Zero;

        if (_cluster != null)
        {
            var h = _cluster.GetHealth();
            totalNodes   = h.TotalNodes;
            healthyNodes = h.HealthyNodes;
            faultedNodes = h.FaultedNodes;
            foreach (var n in h.NodeSnapshots)
            {
                totalIn      += n.TotalMessagesIn;
                totalOut     += n.TotalMessagesOut;
                pending      += n.PendingMessages;
                storedBytes  += n.StoredBytes;
                activeGroups += n.ActiveConsumerGroups;
                if (n.Uptime > uptime) uptime = n.Uptime;
            }
        }

        // Topic count
        int topicCount = 0;
        IReadOnlyList<string> topicNames = Array.Empty<string>();
        if (_storage != null)
        {
            topicNames = await _storage.ListTopicsAsync(ct).ConfigureAwait(false);
            topicCount = topicNames.Count;
        }

        // Outbox pending — use FetchPendingAsync with large batch if Count not available
        long outboxPending = 0;
        if (_outbox != null)
        {
            var pending2 = await _outbox.FetchPendingAsync(int.MaxValue, ct).ConfigureAwait(false);
            outboxPending = pending2.Count;
        }

        // DLQ total
        long dlqTotal = 0;
        if (_dlq != null)
        {
            var dlqTopics = topicNames.Where(t => t.EndsWith(".dlq", StringComparison.OrdinalIgnoreCase));
            foreach (var t in dlqTopics)
                dlqTotal += await _dlq.GetDlqDepthAsync(t, ct).ConfigureAwait(false);
        }

        return new MetricsSnapshot(
            NodeId:               nodeId,
            CollectedAt:          now,
            TotalMessagesIn:      totalIn,
            TotalMessagesOut:     totalOut,
            PendingMessages:      pending,
            StoredBytes:          storedBytes,
            TopicCount:           topicCount,
            ActiveConsumerGroups: activeGroups,
            TotalNodes:           totalNodes,
            HealthyNodes:         healthyNodes,
            FaultedNodes:         faultedNodes,
            OutboxPending:        outboxPending,
            DlqTotal:             dlqTotal,
            Uptime:               uptime
        );
    }
}
