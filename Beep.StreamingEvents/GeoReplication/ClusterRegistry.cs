using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.GeoReplication;

/// <summary>
/// Tracks known remote clusters, monitors their health via periodic heartbeats,
/// and provides lookup services for the replication layer.
/// </summary>
public sealed class ClusterRegistry : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, ClusterEndpoint> _endpoints = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ClusterHealthInfo> _healthStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger<ClusterRegistry> _logger;
    private readonly string _localClusterId;

    private Timer? _heartbeatTimer;
    private readonly TimeSpan _heartbeatInterval;
    private readonly int _unhealthyThreshold;

    /// <summary>Raised when a cluster's health state changes.</summary>
    public event EventHandler<ClusterHealthChangedEventArgs>? HealthChanged;

    /// <summary>Raised when a cluster becomes unreachable after exceeding the unhealthy threshold.</summary>
    public event EventHandler<ClusterUnreachableEventArgs>? ClusterUnreachable;

    /// <summary>
    /// Delegate used by the registry to ping a remote cluster.
    /// Implementations should make a lightweight RPC or HTTP call.
    /// Returns the round-trip time on success, or throws on failure.
    /// </summary>
    public Func<ClusterEndpoint, CancellationToken, Task<TimeSpan>>? PingDelegate { get; set; }

    public ClusterRegistry(
        string localClusterId,
        ILogger<ClusterRegistry> logger,
        TimeSpan? heartbeatInterval = null,
        int unhealthyThreshold = 3)
    {
        ArgumentNullException.ThrowIfNull(logger);
        if (string.IsNullOrWhiteSpace(localClusterId))
            throw new ArgumentException("Local cluster ID is required.", nameof(localClusterId));

        _localClusterId = localClusterId;
        _logger = logger;
        _heartbeatInterval = heartbeatInterval ?? TimeSpan.FromSeconds(10);
        _unhealthyThreshold = unhealthyThreshold;
    }

    // ── Cluster Management ───────────────────────────────────────────────────

    public void Register(ClusterEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (string.IsNullOrWhiteSpace(endpoint.ClusterId))
            throw new ArgumentException("ClusterId is required.", nameof(endpoint));

        _endpoints[endpoint.ClusterId] = endpoint;
        _healthStates.TryAdd(endpoint.ClusterId, new ClusterHealthInfo
        {
            ClusterId = endpoint.ClusterId,
            State = ClusterHealthState.Unknown,
            LastHeartbeat = DateTimeOffset.UtcNow
        });

        _logger.LogInformation("Registered cluster {ClusterId} at {Endpoint} (region={Region}, role={Role})",
            endpoint.ClusterId, endpoint.Endpoint, endpoint.Region, endpoint.Role);
    }

    public bool Remove(string clusterId)
    {
        var removed = _endpoints.TryRemove(clusterId, out _);
        _healthStates.TryRemove(clusterId, out _);
        if (removed)
            _logger.LogInformation("Removed cluster {ClusterId} from registry", clusterId);
        return removed;
    }

    public ClusterEndpoint? Get(string clusterId)
        => _endpoints.TryGetValue(clusterId, out var ep) ? ep : null;

    public IReadOnlyList<ClusterEndpoint> GetAll()
        => _endpoints.Values.ToList();

    public ClusterHealthInfo? GetHealth(string clusterId)
        => _healthStates.TryGetValue(clusterId, out var h) ? h : null;

    public IReadOnlyList<ClusterHealthInfo> GetAllHealth()
        => _healthStates.Values.ToList();

    public string LocalClusterId => _localClusterId;

    // ── Heartbeat ────────────────────────────────────────────────────────────

    /// <summary>
    /// Starts the periodic heartbeat timer that pings all registered clusters.
    /// </summary>
    public void StartHeartbeat()
    {
        if (_heartbeatTimer is not null) return;

        _heartbeatTimer = new Timer(
            _ => _ = RunHeartbeatAsync(CancellationToken.None),
            null,
            _heartbeatInterval,
            _heartbeatInterval);

        _logger.LogInformation("Cluster heartbeat started (interval={Interval})", _heartbeatInterval);
    }

    /// <summary>
    /// Runs a single heartbeat cycle against all registered clusters.
    /// </summary>
    public async Task RunHeartbeatAsync(CancellationToken ct)
    {
        if (PingDelegate is null) return;

        var tasks = _endpoints.Values.Select(ep => PingClusterAsync(ep, ct));
        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private async Task PingClusterAsync(ClusterEndpoint endpoint, CancellationToken ct)
    {
        if (PingDelegate is null) return;
        if (endpoint.ClusterId == _localClusterId) return;

        var healthInfo = _healthStates.GetOrAdd(endpoint.ClusterId, id => new ClusterHealthInfo
        {
            ClusterId = id,
            State = ClusterHealthState.Unknown
        });

        var previousState = healthInfo.State;

        try
        {
            var sw = Stopwatch.StartNew();
            var rtt = await PingDelegate(endpoint, ct).ConfigureAwait(false);
            sw.Stop();

            healthInfo.LastHeartbeat = DateTimeOffset.UtcNow;
            healthInfo.LastRoundTripTime = rtt;
            healthInfo.ConsecutiveFailures = 0;
            healthInfo.State = ClusterHealthState.Healthy;
        }
        catch (Exception ex)
        {
            healthInfo.ConsecutiveFailures++;

            if (healthInfo.ConsecutiveFailures >= _unhealthyThreshold)
            {
                healthInfo.State = ClusterHealthState.Unreachable;
                _logger.LogWarning("Cluster {ClusterId} is UNREACHABLE after {Failures} consecutive failures",
                    endpoint.ClusterId, healthInfo.ConsecutiveFailures);

                ClusterUnreachable?.Invoke(this, new ClusterUnreachableEventArgs(
                    endpoint.ClusterId, healthInfo.ConsecutiveFailures, ex));
            }
            else
            {
                healthInfo.State = ClusterHealthState.Degraded;
                _logger.LogDebug("Heartbeat to {ClusterId} failed ({Failures}/{Threshold}): {Error}",
                    endpoint.ClusterId, healthInfo.ConsecutiveFailures, _unhealthyThreshold, ex.Message);
            }
        }

        if (healthInfo.State != previousState)
        {
            HealthChanged?.Invoke(this, new ClusterHealthChangedEventArgs(
                endpoint.ClusterId, previousState, healthInfo.State));
        }
    }

    // ── Disposal ─────────────────────────────────────────────────────────────

    public async ValueTask DisposeAsync()
    {
        if (_heartbeatTimer is not null)
        {
            await _heartbeatTimer.DisposeAsync().ConfigureAwait(false);
            _heartbeatTimer = null;
        }
    }
}

// ── Event Args ───────────────────────────────────────────────────────────────

public sealed class ClusterHealthChangedEventArgs : EventArgs
{
    public string ClusterId { get; }
    public ClusterHealthState PreviousState { get; }
    public ClusterHealthState NewState { get; }

    public ClusterHealthChangedEventArgs(string clusterId, ClusterHealthState previous, ClusterHealthState current)
    {
        ClusterId = clusterId;
        PreviousState = previous;
        NewState = current;
    }
}

public sealed class ClusterUnreachableEventArgs : EventArgs
{
    public string ClusterId { get; }
    public int ConsecutiveFailures { get; }
    public Exception? LastException { get; }

    public ClusterUnreachableEventArgs(string clusterId, int failures, Exception? lastException)
    {
        ClusterId = clusterId;
        ConsecutiveFailures = failures;
        LastException = lastException;
    }
}
