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
    // ═════════════════════════════════════════════════════════════════════════
    // Single source of truth for live cluster topology
    //
    // Design principle:
    //   Broker  = authoritative source for what is actually running
    //             (node ids, host/port, cluster id, controller)
    //   Registry = enrichment-only — adds human labels, custom roles, storage
    //              config.  Registry data never replaces broker topology.
    //
    // GetClusterSummaryAsync and GetNodesAsync both call GetLiveClusterAsync()
    // so NodeCount in the summary always equals the count returned by GetNodes.
    // ═════════════════════════════════════════════════════════════════════════

    private readonly record struct LiveClusterData(
        string                        ClusterId,
        int                           ControllerId,
        IReadOnlyList<NodeSummaryDto> Nodes);

    /// <summary>
    /// Single broker describe + optional registry enrichment.
    /// Throws <see cref="InvalidOperationException"/> when the broker is not connected.
    /// All other exceptions propagate to callers.
    /// </summary>
    private async Task<LiveClusterData> GetLiveClusterAsync(CancellationToken ct)
    {
        var info = await _brokerAdminClient.DescribeClusterAsync(ct).ConfigureAwait(false);

        var brokerNodes = info.Brokers
            .Select(b => new NodeSummaryDto
            {
                NodeId            = b.BrokerId.ToString(),
                ClusterId         = info.ClusterId,
                Role              = b.BrokerId == info.ControllerId ? "ControllerBroker" : "Broker",
                Status            = "Running",
                Host              = b.Host ?? "localhost",
                Port              = b.Port,
                Url               = $"http://{(b.Host ?? "localhost")}:{b.Port}",
                Label             = b.BrokerId.ToString(),
                StorageProvider   = "memory",
                ClusterSeedCount  = 0,
                ReplicationFactor = 1,
                CpuPercent        = null,
                MemoryPercent     = null,
            })
            .ToList();

        var enriched = await EnrichWithRegistryAsync(brokerNodes, ct).ConfigureAwait(false);

        return new LiveClusterData(info.ClusterId, info.ControllerId, enriched);
    }

    /// <summary>
    /// Merges registry metadata into the broker-sourced node list.
    /// Only human-meaningful fields (Label, Role, StorageProvider, seeds,
    /// replication factor, Uptime) are taken from the registry.
    /// Broker fields (NodeId, ClusterId, Host, Port, Url, Status) are never replaced.
    /// </summary>
    private async Task<IReadOnlyList<NodeSummaryDto>> EnrichWithRegistryAsync(
        IReadOnlyList<NodeSummaryDto> brokerNodes, CancellationToken ct)
    {
        if (_nodeAdminManager is null)
            return brokerNodes;

        IReadOnlyList<NodeSummaryDto> registeredNodes;
        try
        {
            registeredNodes = await _nodeAdminManager.GetNodeSummariesAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Registry enrichment failed; broker-only node data will be used");
            return brokerNodes;
        }

        if (registeredNodes.Count == 0)
            return brokerNodes;

        var registryById = registeredNodes
            .ToDictionary(n => n.NodeId, StringComparer.OrdinalIgnoreCase);

        return brokerNodes
            .Select(n =>
            {
                if (!registryById.TryGetValue(n.NodeId, out var reg))
                    return n;

                return n with
                {
                    Label             = reg.Label ?? n.Label,
                    Role              = !string.IsNullOrWhiteSpace(reg.Role)            ? reg.Role            : n.Role,
                    StorageProvider   = !string.IsNullOrWhiteSpace(reg.StorageProvider) ? reg.StorageProvider : n.StorageProvider,
                    ClusterSeedCount  = reg.ClusterSeedCount  > 0 ? reg.ClusterSeedCount  : n.ClusterSeedCount,
                    ReplicationFactor = reg.ReplicationFactor > 0 ? reg.ReplicationFactor : n.ReplicationFactor,
                    Uptime            = reg.Uptime ?? n.Uptime,
                };
            })
            .ToList();
    }

    // ── C1: Cluster Summary ───────────────────────────────────────────────────

    public async Task<OperationResult<ClusterSummaryDto>> GetClusterSummaryAsync(
        CancellationToken ct = default)
    {
        try
        {
            var live = await GetLiveClusterAsync(ct).ConfigureAwait(false);
            var dto = new ClusterSummaryDto
            {
                ClusterId    = live.ClusterId,
                NodeCount    = live.Nodes.Count,       // always consistent with GetNodesAsync
                LeaderNodeId = live.ControllerId.ToString(),
                TopicCount   = _runtimeReadModel.AllTopics.Count(),
                Nodes        = live.Nodes,             // populated so SignalR live-update reducer works
            };
            return OperationResult<ClusterSummaryDto>.Ok(dto);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex,
                "Broker admin client unavailable; returning minimal in-memory cluster summary");

            return OperationResult<ClusterSummaryDto>.Ok(new ClusterSummaryDto
            {
                ClusterId    = "in-memory",
                NodeCount    = 0,
                LeaderNodeId = "0",
                TopicCount   = _runtimeReadModel.AllTopics.Count(),
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to describe cluster");
            return OperationResult<ClusterSummaryDto>.Fail($"Failed to describe cluster: {ex.Message}", 500);
        }
    }

    // ── C2: Node List ─────────────────────────────────────────────────────────

    public async Task<OperationResult<IReadOnlyList<NodeSummaryDto>>> GetNodesAsync(
        CancellationToken ct = default)
    {
        try
        {
            var live = await GetLiveClusterAsync(ct).ConfigureAwait(false);
            return OperationResult<IReadOnlyList<NodeSummaryDto>>.Ok(live.Nodes);
        }
        catch (InvalidOperationException ex)
        {
            // Broker offline — fall back to registry so the UI still has something.
            _logger.LogWarning(ex,
                "Broker admin client unavailable; falling back to registry for node list");

            if (_nodeAdminManager is not null)
            {
                try
                {
                    var nodes = await _nodeAdminManager.GetNodeSummariesAsync(ct).ConfigureAwait(false);
                    return OperationResult<IReadOnlyList<NodeSummaryDto>>.Ok(nodes);
                }
                catch (Exception innerEx)
                {
                    _logger.LogError(innerEx, "Registry fallback also failed during node list");
                }
            }

            return OperationResult<IReadOnlyList<NodeSummaryDto>>.Ok(Array.Empty<NodeSummaryDto>());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list cluster nodes");
            return OperationResult<IReadOnlyList<NodeSummaryDto>>.Fail($"Failed to list cluster nodes: {ex.Message}", 500);
        }
    }

    // ── C3: Node Health Snapshots ────────────────────────────────────────────

    public Task<OperationResult<IReadOnlyList<NodeHealthDto>>> GetNodeHealthAsync(
        CancellationToken ct = default)
    {
        if (_watchdog is null)
            return Task.FromResult(OperationResult<IReadOnlyList<NodeHealthDto>>.Fail("Watchdog not configured.", 501));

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

            return Task.FromResult(OperationResult<IReadOnlyList<NodeHealthDto>>.Ok(dtos));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get node health snapshots");
            return Task.FromResult(OperationResult<IReadOnlyList<NodeHealthDto>>.Fail(
                $"Failed to get node health snapshots: {ex.Message}", 500));
        }
    }
}
