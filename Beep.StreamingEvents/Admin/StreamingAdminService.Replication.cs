using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // ── C4: ISR Status ───────────────────────────────────────────────────

    public async Task<OperationResult<IsrStatusDto>> GetIsrStatusAsync(
        CancellationToken ct = default)
    {
        if (_replicationManager is null)
            return OperationResult<IsrStatusDto>.Fail(
                "Replication manager is not configured", 501);

        try
        {
            var topics = await _storageProvider.ListTopicsAsync(ct).ConfigureAwait(false);
            var partitions = new List<TopicPartitionIsrDto>();

            foreach (var topic in topics)
            {
                var meta = await _storageProvider.GetTopicMetadataAsync(topic, ct)
                    .ConfigureAwait(false);

                for (int p = 0; p < meta.PartitionCount; p++)
                {
                    var isr = _replicationManager.GetISR(topic, p);
                    var hw  = _replicationManager.GetHighWatermark(topic, p);

                    var lags = new List<ReplicaLagDto>();
                    foreach (var replicaId in isr)
                    {
                        var lag = _replicationManager.GetReplicationLag(topic, p, replicaId);
                        lags.Add(new ReplicaLagDto(
                            lag.FollowerId,
                            lag.LeaderOffset,
                            lag.FollowerOffset,
                            lag.LagMessages,
                            lag.LagTime,
                            lag.InSync));
                    }

                    partitions.Add(new TopicPartitionIsrDto(topic, p, hw, isr, lags));
                }
            }

            return OperationResult<IsrStatusDto>.Ok(new IsrStatusDto(partitions));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get ISR status");
            return OperationResult<IsrStatusDto>.Fail(
                $"Failed to get ISR status: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<TopicPartitionIsrDto>> GetPartitionIsrAsync(
        string topic, int partition, CancellationToken ct = default)
    {
        if (_replicationManager is null)
            return OperationResult<TopicPartitionIsrDto>.Fail(
                "Replication manager is not configured", 501);

        try
        {
            var isr = _replicationManager.GetISR(topic, partition);
            var hw  = _replicationManager.GetHighWatermark(topic, partition);

            var lags = new List<ReplicaLagDto>();
            foreach (var replicaId in isr)
            {
                var lag = _replicationManager.GetReplicationLag(topic, partition, replicaId);
                lags.Add(new ReplicaLagDto(
                    lag.FollowerId,
                    lag.LeaderOffset,
                    lag.FollowerOffset,
                    lag.LagMessages,
                    lag.LagTime,
                    lag.InSync));
            }

            return OperationResult<TopicPartitionIsrDto>.Ok(
                new TopicPartitionIsrDto(topic, partition, hw, isr, lags));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get ISR for {Topic}/{Partition}", topic, partition);
            return OperationResult<TopicPartitionIsrDto>.Fail(
                $"Failed to get partition ISR: {ex.Message}", 500);
        }
    }
}
