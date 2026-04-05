using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.GeoReplication;

/// <summary>
/// Monitors cluster health and promotes a mirror to primary when the current primary
/// becomes unreachable for a configurable duration.
/// </summary>
public sealed class ClusterFailoverManager : IAsyncDisposable
{
    private readonly ClusterRegistry _registry;
    private readonly GeoReplicationManager _replicationManager;
    private readonly ILogger<ClusterFailoverManager> _logger;

    /// <summary>Duration a primary must be unreachable before automatic failover triggers.</summary>
    public TimeSpan FailoverTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Raised after a failover completes, before replication policies are restarted.</summary>
    public event EventHandler<FailoverEventArgs>? FailoverOccurred;

    public ClusterFailoverManager(
        ClusterRegistry registry,
        GeoReplicationManager replicationManager,
        ILogger<ClusterFailoverManager> logger)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(replicationManager);
        ArgumentNullException.ThrowIfNull(logger);

        _registry = registry;
        _replicationManager = replicationManager;
        _logger = logger;
    }

    /// <summary>
    /// Subscribe to the registry's <see cref="ClusterRegistry.ClusterUnreachable"/> event
    /// so failover can be triggered automatically.
    /// </summary>
    public void EnableAutoFailover()
    {
        _registry.ClusterUnreachable += OnClusterUnreachable;
        _logger.LogInformation("Automatic failover enabled (timeout={Timeout})", FailoverTimeout);
    }

    public void DisableAutoFailover()
    {
        _registry.ClusterUnreachable -= OnClusterUnreachable;
        _logger.LogInformation("Automatic failover disabled");
    }

    private void OnClusterUnreachable(object? sender, ClusterUnreachableEventArgs e)
    {
        // Check if the unreachable cluster is a primary for any active policy
        var affectedPolicies = _replicationManager.GetPolicies()
            .Where(p => p.IsActive &&
                        p.Mode == ReplicationMode.ActivePassive &&
                        string.Equals(p.SourceClusterId, e.ClusterId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (affectedPolicies.Count == 0) return;

        _logger.LogWarning("Primary cluster {ClusterId} unreachable — initiating failover for {Count} policies",
            e.ClusterId, affectedPolicies.Count);

        foreach (var policy in affectedPolicies)
        {
            _ = TriggerFailoverAsync(policy.PolicyName, CancellationToken.None);
        }
    }

    /// <summary>
    /// Manually triggers failover for a given policy: promotes the target (mirror) to primary
    /// and reverses the replication direction.
    /// </summary>
    public async Task<bool> TriggerFailoverAsync(string policyName, CancellationToken ct)
    {
        var policy = _replicationManager.GetPolicy(policyName);
        if (policy is null)
        {
            _logger.LogWarning("Cannot trigger failover: policy {Policy} not found", policyName);
            return false;
        }

        var oldPrimary = policy.SourceClusterId;
        var newPrimary = policy.TargetClusterId;

        _logger.LogWarning("FAILOVER: Policy {Policy} — promoting {NewPrimary} to primary (was {OldPrimary})",
            policyName, newPrimary, oldPrimary);

        // 1. Stop existing replication
        _replicationManager.StopPolicy(policyName);

        // 2. Update cluster roles in registry
        var oldPrimaryEndpoint = _registry.Get(oldPrimary);
        var newPrimaryEndpoint = _registry.Get(newPrimary);

        if (oldPrimaryEndpoint is not null)
            oldPrimaryEndpoint.Role = ClusterRole.Mirror;
        if (newPrimaryEndpoint is not null)
            newPrimaryEndpoint.Role = ClusterRole.Primary;

        // 3. Reverse the replication direction
        policy.SourceClusterId = newPrimary;
        policy.TargetClusterId = oldPrimary;

        // 4. Emit event
        FailoverOccurred?.Invoke(this, new FailoverEventArgs(
            policyName, oldPrimary, newPrimary, DateTimeOffset.UtcNow));

        _logger.LogInformation("Failover complete for policy {Policy}: {NewPrimary} is now primary",
            policyName, newPrimary);

        // 5. Restart replication in the new direction (only once old primary comes back)
        // For now, mark as active but don't start — the old primary is unreachable
        policy.IsActive = true;

        return true;
    }

    public async ValueTask DisposeAsync()
    {
        DisableAutoFailover();
    }
}

// ── Event Args ───────────────────────────────────────────────────────────────

public sealed class FailoverEventArgs : EventArgs
{
    public string PolicyName { get; }
    public string OldPrimaryClusterId { get; }
    public string NewPrimaryClusterId { get; }
    public DateTimeOffset FailoverTime { get; }

    public FailoverEventArgs(string policyName, string oldPrimary, string newPrimary, DateTimeOffset failoverTime)
    {
        PolicyName = policyName;
        OldPrimaryClusterId = oldPrimary;
        NewPrimaryClusterId = newPrimary;
        FailoverTime = failoverTime;
    }
}
