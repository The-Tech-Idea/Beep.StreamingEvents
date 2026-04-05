using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.GeoReplication;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // ── Optional geo-replication services ─────────────────────────────────────
    private ClusterRegistry?          _clusterRegistry;
    private GeoReplicationManager?    _geoReplicationManager;
    private ClusterFailoverManager?   _clusterFailoverManager;
    private ReplicationMonitor?       _replicationMonitor;

    /// <summary>
    /// Sets the optional geo-replication services for admin methods.
    /// </summary>
    public void SetGeoReplicationServices(
        ClusterRegistry          registry,
        GeoReplicationManager    replicationManager,
        ClusterFailoverManager   failoverManager,
        ReplicationMonitor       monitor)
    {
        _clusterRegistry        = registry;
        _geoReplicationManager  = replicationManager;
        _clusterFailoverManager = failoverManager;
        _replicationMonitor     = monitor;
    }

    // ─── Phase 7b – Geo-Replication: Clusters ────────────────────────────────

    public Task<OperationResult<IReadOnlyList<RemoteClusterDto>>> ListRemoteClustersAsync(CancellationToken ct = default)
    {
        if (_clusterRegistry is null)
            return Task.FromResult(OperationResult<IReadOnlyList<RemoteClusterDto>>.Fail("Geo-replication not configured.", 501));

        var clusters = _clusterRegistry.GetAll();
        var healthMap = _clusterRegistry.GetAllHealth().ToDictionary(h => h.ClusterId, StringComparer.OrdinalIgnoreCase);

        var dtos = clusters.Select(c =>
        {
            healthMap.TryGetValue(c.ClusterId, out var health);
            return new RemoteClusterDto
            {
                ClusterId           = c.ClusterId,
                Endpoint            = c.Endpoint,
                Region              = c.Region,
                Role                = c.Role.ToString(),
                HealthState         = health?.State.ToString() ?? "Unknown",
                LastHeartbeat       = health?.LastHeartbeat.UtcDateTime ?? default,
                LastRoundTripMs     = health?.LastRoundTripTime?.TotalMilliseconds,
                ConsecutiveFailures = health?.ConsecutiveFailures ?? 0
            };
        }).ToList();

        return Task.FromResult(OperationResult<IReadOnlyList<RemoteClusterDto>>.Ok(dtos));
    }

    public Task<OperationResult<RemoteClusterDto>> RegisterClusterAsync(
        RegisterClusterViewModel vm, CancellationToken ct = default)
    {
        if (_clusterRegistry is null)
            return Task.FromResult(OperationResult<RemoteClusterDto>.Fail("Geo-replication not configured.", 501));

        if (string.IsNullOrWhiteSpace(vm.ClusterId) || string.IsNullOrWhiteSpace(vm.Endpoint))
            return Task.FromResult(OperationResult<RemoteClusterDto>.Fail("ClusterId and Endpoint are required.", 400));

        if (!Enum.TryParse<ClusterRole>(vm.Role, true, out var role))
            role = ClusterRole.Primary;

        var endpoint = new ClusterEndpoint
        {
            ClusterId = vm.ClusterId,
            Endpoint  = vm.Endpoint,
            Region    = vm.Region,
            Role      = role,
            AuthToken = vm.AuthToken
        };

        _clusterRegistry.Register(endpoint);

        var dto = new RemoteClusterDto
        {
            ClusterId     = vm.ClusterId,
            Endpoint      = vm.Endpoint,
            Region        = vm.Region,
            Role          = role.ToString(),
            HealthState   = "Unknown",
            LastHeartbeat = default
        };

        return Task.FromResult(OperationResult<RemoteClusterDto>.Ok(dto));
    }

    public Task<OperationResult<bool>> RemoveClusterAsync(string clusterId, CancellationToken ct = default)
    {
        if (_clusterRegistry is null)
            return Task.FromResult(OperationResult<bool>.Fail("Geo-replication not configured.", 501));

        var removed = _clusterRegistry.Remove(clusterId);
        return removed
            ? Task.FromResult(OperationResult<bool>.Ok(true))
            : Task.FromResult(OperationResult<bool>.NotFound($"Cluster '{clusterId}' not found."));
    }

    // ─── Phase 7b – Geo-Replication: Policies ────────────────────────────────

    public Task<OperationResult<IReadOnlyList<ReplicationPolicyDto>>> ListReplicationPoliciesAsync(CancellationToken ct = default)
    {
        if (_geoReplicationManager is null)
            return Task.FromResult(OperationResult<IReadOnlyList<ReplicationPolicyDto>>.Fail("Geo-replication not configured.", 501));

        var policies = _geoReplicationManager.GetPolicies();

        var dtos = policies.Select(p => new ReplicationPolicyDto
        {
            PolicyName       = p.PolicyName,
            SourceClusterId  = p.SourceClusterId,
            TargetClusterId  = p.TargetClusterId,
            Mode             = p.Mode.ToString(),
            ConflictStrategy = p.ConflictStrategy.ToString(),
            Topics           = p.Topics,
            ExcludeTopics    = p.ExcludeTopics,
            SyncIntervalMs   = p.SyncInterval.TotalMilliseconds,
            MaxBatchSize     = p.MaxBatchSize,
            IsActive         = p.IsActive,
            IsRunning        = _geoReplicationManager.IsPolicyRunning(p.PolicyName)
        }).ToList();

        return Task.FromResult(OperationResult<IReadOnlyList<ReplicationPolicyDto>>.Ok(dtos));
    }

    public Task<OperationResult<ReplicationPolicyDto>> CreateReplicationPolicyAsync(
        CreateReplicationPolicyViewModel vm, CancellationToken ct = default)
    {
        if (_geoReplicationManager is null)
            return Task.FromResult(OperationResult<ReplicationPolicyDto>.Fail("Geo-replication not configured.", 501));

        if (string.IsNullOrWhiteSpace(vm.PolicyName))
            return Task.FromResult(OperationResult<ReplicationPolicyDto>.Fail("PolicyName is required.", 400));

        if (!Enum.TryParse<ReplicationMode>(vm.Mode, true, out var mode))
            mode = ReplicationMode.ActivePassive;
        if (!Enum.TryParse<ConflictResolution>(vm.ConflictStrategy, true, out var conflict))
            conflict = ConflictResolution.LastWriterWins;

        var policy = new ReplicationPolicyConfig
        {
            PolicyName       = vm.PolicyName,
            SourceClusterId  = vm.SourceClusterId,
            TargetClusterId  = vm.TargetClusterId,
            Mode             = mode,
            ConflictStrategy = conflict,
            Topics           = vm.Topics ?? new(),
            ExcludeTopics    = vm.ExcludeTopics ?? new(),
            SyncInterval     = TimeSpan.FromMilliseconds(vm.SyncIntervalMs),
            MaxBatchSize     = vm.MaxBatchSize,
            IsActive         = true
        };

        _geoReplicationManager.AddPolicy(policy);

        var dto = new ReplicationPolicyDto
        {
            PolicyName       = policy.PolicyName,
            SourceClusterId  = policy.SourceClusterId,
            TargetClusterId  = policy.TargetClusterId,
            Mode             = policy.Mode.ToString(),
            ConflictStrategy = policy.ConflictStrategy.ToString(),
            Topics           = policy.Topics,
            ExcludeTopics    = policy.ExcludeTopics,
            SyncIntervalMs   = policy.SyncInterval.TotalMilliseconds,
            MaxBatchSize     = policy.MaxBatchSize,
            IsActive         = true,
            IsRunning        = false
        };

        return Task.FromResult(OperationResult<ReplicationPolicyDto>.Ok(dto));
    }

    public Task<OperationResult<bool>> DeleteReplicationPolicyAsync(string policyName, CancellationToken ct = default)
    {
        if (_geoReplicationManager is null)
            return Task.FromResult(OperationResult<bool>.Fail("Geo-replication not configured.", 501));

        var removed = _geoReplicationManager.RemovePolicy(policyName);
        return removed
            ? Task.FromResult(OperationResult<bool>.Ok(true))
            : Task.FromResult(OperationResult<bool>.NotFound($"Policy '{policyName}' not found."));
    }

    // ─── Phase 7b – Geo-Replication: Status & Control ────────────────────────

    public Task<OperationResult<ReplicationStatusDto>> GetReplicationStatusAsync(
        string policyName, CancellationToken ct = default)
    {
        if (_replicationMonitor is null || _geoReplicationManager is null)
            return Task.FromResult(OperationResult<ReplicationStatusDto>.Fail("Geo-replication not configured.", 501));

        var policy = _geoReplicationManager.GetPolicy(policyName);
        if (policy is null)
            return Task.FromResult(OperationResult<ReplicationStatusDto>.NotFound($"Policy '{policyName}' not found."));

        var snapshot = _replicationMonitor.GetSnapshot(policyName);
        var dto = new ReplicationStatusDto
        {
            PolicyName         = policyName,
            MessagesReplicated = snapshot?.MessagesReplicated ?? 0,
            Errors             = snapshot?.Errors ?? 0,
            Skipped            = snapshot?.Skipped ?? 0,
            BytesReplicated    = snapshot?.BytesReplicated ?? 0,
            ThroughputPerSec   = snapshot?.ThroughputPerSecond ?? 0,
            Uptime             = snapshot?.Uptime ?? TimeSpan.Zero
        };

        return Task.FromResult(OperationResult<ReplicationStatusDto>.Ok(dto));
    }

    public Task<OperationResult<bool>> PauseReplicationAsync(string policyName, CancellationToken ct = default)
    {
        if (_geoReplicationManager is null)
            return Task.FromResult(OperationResult<bool>.Fail("Geo-replication not configured.", 501));

        var policy = _geoReplicationManager.GetPolicy(policyName);
        if (policy is null)
            return Task.FromResult(OperationResult<bool>.NotFound($"Policy '{policyName}' not found."));

        _geoReplicationManager.PausePolicy(policyName);
        return Task.FromResult(OperationResult<bool>.Ok(true));
    }

    public Task<OperationResult<bool>> ResumeReplicationAsync(string policyName, CancellationToken ct = default)
    {
        if (_geoReplicationManager is null)
            return Task.FromResult(OperationResult<bool>.Fail("Geo-replication not configured.", 501));

        var policy = _geoReplicationManager.GetPolicy(policyName);
        if (policy is null)
            return Task.FromResult(OperationResult<bool>.NotFound($"Policy '{policyName}' not found."));

        _geoReplicationManager.ResumePolicy(policyName);
        return Task.FromResult(OperationResult<bool>.Ok(true));
    }

    public async Task<OperationResult<bool>> TriggerFailoverAsync(string policyName, CancellationToken ct = default)
    {
        if (_clusterFailoverManager is null)
            return OperationResult<bool>.Fail("Geo-replication failover not configured.", 501);

        var success = await _clusterFailoverManager.TriggerFailoverAsync(policyName, ct).ConfigureAwait(false);
        return success
            ? OperationResult<bool>.Ok(true)
            : OperationResult<bool>.NotFound($"Policy '{policyName}' not found or failover failed.");
    }
}
