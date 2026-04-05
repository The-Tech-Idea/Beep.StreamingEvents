using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>One partition's lag snapshot.</summary>
public sealed record PartitionLag(
    string TopicName,
    int    Partition,
    long   Hwm,
    long   Committed,
    long   Lag);

/// <summary>
/// Computes per-partition consumer lag (HWM − committed offset) for a given group.
/// </summary>
public sealed class LagCalculatorService
{
    private readonly IStreamStorageProvider _storage;

    public LagCalculatorService(IStreamStorageProvider storage)
        => _storage = storage ?? throw new ArgumentNullException(nameof(storage));

    /// <summary>
    /// Returns one <see cref="PartitionLag"/> entry per committed partition.
    /// Lag is clamped to 0 so brief read-ahead never produces negative values.
    /// </summary>
    public async Task<IReadOnlyList<PartitionLag>> ComputeAsync(
        string groupId,
        CancellationToken ct = default)
    {
        var offsets = await _storage.ListConsumerGroupOffsetsAsync(groupId, ct).ConfigureAwait(false);
        var results = new List<PartitionLag>(offsets.Count);

        foreach (var entry in offsets)
        {
            var hwm = await _storage
                .GetLatestOffsetAsync(entry.Topic, entry.Partition, ct)
                .ConfigureAwait(false);

            results.Add(new PartitionLag(
                entry.Topic,
                entry.Partition,
                hwm,
                entry.CommittedOffset,
                Math.Max(0L, hwm - entry.CommittedOffset)));
        }

        return results;
    }

    /// <summary>
    /// Sum of lag across all partitions for this group.
    /// </summary>
    public async Task<long> TotalLagAsync(string groupId, CancellationToken ct = default)
    {
        var lags = await ComputeAsync(groupId, ct).ConfigureAwait(false);
        long total = 0;
        foreach (var p in lags) total += p.Lag;
        return total;
    }
}
