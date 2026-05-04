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
    public async Task<OperationResult<ClusterSummaryDto>> GetClusterSummaryAsync(CancellationToken ct = default)
    {
        try
        {
            var info = await _brokerAdminClient.DescribeClusterAsync(ct).ConfigureAwait(false);
            var dto = new ClusterSummaryDto
            {
                ClusterId    = info.ClusterId,
                NodeCount    = info.BrokerCount,
                LeaderNodeId = info.ControllerId.ToString(),
                TopicCount   = _runtimeReadModel.AllTopics.Count(),
            };
            return OperationResult<ClusterSummaryDto>.Ok(dto);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex,
                "Broker admin client unavailable; returning in-memory cluster summary");

            var dto = new ClusterSummaryDto
            {
                ClusterId    = "in-memory",
                NodeCount    = 0,
                LeaderNodeId = "0",
                TopicCount   = _runtimeReadModel.AllTopics.Count(),
            };
            return OperationResult<ClusterSummaryDto>.Ok(dto);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to describe cluster");
            return OperationResult<ClusterSummaryDto>.Fail("Failed to retrieve cluster information", 500);
        }
    }

    public async Task<OperationResult<IReadOnlyList<NodeSummaryDto>>> GetNodesAsync(CancellationToken ct = default)
    {
        // ── Registry path (normal mode) ───────────────────────────────────────
        if (_nodeAdminManager is not null)
        {
            try
            {
                var nodes = await _nodeAdminManager.GetNodeSummariesAsync(ct).ConfigureAwait(false);
                return OperationResult<IReadOnlyList<NodeSummaryDto>>.Ok(nodes);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to list registered nodes");
                return OperationResult<IReadOnlyList<NodeSummaryDto>>.Fail("Failed to retrieve node list", 500);
            }
        }

        // ── Broker fallback (no registry configured) ──────────────────────────
        try
        {
            var info = await _brokerAdminClient.DescribeClusterAsync(ct).ConfigureAwait(false);
            var nodes = info.Brokers
                .Select(b => new NodeSummaryDto
                {
                    NodeId    = b.BrokerId.ToString(),
                    ClusterId = info.ClusterId,
                    Role      = b.BrokerId == info.ControllerId ? "ControllerBroker" : "Broker",
                    Status    = "Running",
                    Host      = b.Host ?? "localhost",
                    Port      = b.Port,
                    Url       = $"http://{(b.Host ?? "localhost")}:{b.Port}",
                    Label     = b.BrokerId.ToString(),
                    StorageProvider = "memory",
                    ClusterSeedCount = 0,
                    ReplicationFactor = 1,
                    CpuPercent    = null,
                    MemoryPercent = null,
                })
                .ToList();
            return OperationResult<IReadOnlyList<NodeSummaryDto>>.Ok(nodes);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex,
                "Broker admin client unavailable; returning an empty node list");

            // No broker connected and no registry — return empty, not an error.
            return OperationResult<IReadOnlyList<NodeSummaryDto>>.Ok(Array.Empty<NodeSummaryDto>());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list cluster nodes via broker");
            return OperationResult<IReadOnlyList<NodeSummaryDto>>.Fail("Failed to retrieve node list", 500);
        }
    }

    // ── C3: Node Health Snapshots ────────────────────────────────────────

    public Task<OperationResult<IReadOnlyList<NodeHealthDto>>> GetNodeHealthAsync(
        CancellationToken ct = default)
    {
        if (_watchdog is null)
            return Task.FromResult(OperationResult<IReadOnlyList<NodeHealthDto>>.Fail(
                "Watchdog is not configured", 501));

        try
        {
            var snapshots = _watchdog.GetAllHealth();
            var dtos = snapshots.Select(kvp => new NodeHealthDto
            {
                NodeId               = kvp.Key,
                Status               = kvp.Value.Status.ToString(),
                Timestamp            = kvp.Value.Timestamp,
                Uptime               = kvp.Value.Uptime,
                TopicCount           = kvp.Value.TopicCount,
                TotalMessagesIn      = kvp.Value.TotalMessagesIn,
                TotalMessagesOut     = kvp.Value.TotalMessagesOut,
                PendingMessages      = kvp.Value.PendingMessages,
                StoredBytes          = kvp.Value.StoredBytes,
                ActiveConsumerGroups = kvp.Value.ActiveConsumerGroups,
                ErrorMessage         = kvp.Value.ErrorMessage,
                IngressBytes         = kvp.Value.IngressBytes,
                EgressBytes          = kvp.Value.EgressBytes,
                DiskCapacityBytes    = kvp.Value.DiskCapacityBytes,
                DiskFreeBytes        = kvp.Value.DiskFreeBytes,
            }).ToList();

            return Task.FromResult(OperationResult<IReadOnlyList<NodeHealthDto>>.Ok(
                (IReadOnlyList<NodeHealthDto>)dtos));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get node health snapshots");
            return Task.FromResult(OperationResult<IReadOnlyList<NodeHealthDto>>.Fail(
                $"Failed to get node health: {ex.Message}", 500));
        }
    }
}
