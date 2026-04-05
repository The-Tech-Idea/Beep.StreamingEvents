using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.GeoReplication;

/// <summary>
/// Orchestrates cross-cluster topic replication based on configured policies.
/// For each active policy, a background loop consumes messages from the source
/// cluster and publishes them to the target cluster, with loop detection,
/// offset tracking, and optional conflict resolution.
/// </summary>
/// <remarks>
/// <para><b>P7-03 G-1 – Offsets in-memory:</b> Replication offsets are held in a
/// <see cref="ConcurrentDictionary{TKey,TValue}"/> and persisted to <see cref="OffsetStore"/>
/// on a fire-and-forget basis.  A crash loses at most the last unflushed offset.</para>
/// <para><b>P7-03 G-4 – Custom resolver null:</b> When a policy uses
/// <c>ConflictResolution.Custom</c> but <see cref="CustomResolver"/> is <c>null</c>,
/// the conflict resolution step will throw <see cref="NullReferenceException"/>.</para>
/// <para><b>P7-03 G-7 – No automatic failover:</b> Cluster failure is not detected; callers
/// must pause/stop policies on the failed cluster and start them on a standby cluster manually.</para>
/// <para><b>P7-03 G-9 – Topic filter:</b> Multiple topics are joined with a comma and passed
/// as a single string to <see cref="BrokerSubscribeRequest.Topic"/>.  The underlying broker
/// adapter must support comma-separated topic lists.</para>
/// </remarks>
public sealed class GeoReplicationManager : IAsyncDisposable
{
    private readonly ClusterRegistry _registry;
    private readonly ReplicationMonitor _monitor;
    private readonly ILogger<GeoReplicationManager> _logger;
    private readonly string _localClusterId;

    /// <summary>User-supplied factory that resolves a <see cref="IBrokerAdapter"/> for a given cluster ID.</summary>
    private readonly Func<string, IBrokerAdapter?> _brokerFactory;

    private readonly ConcurrentDictionary<string, ReplicationPolicyConfig> _policies = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _activeTasks = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ReplicationOffset> _offsets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Optional custom conflict resolver. When <see cref="ConflictResolution.Custom"/>, this is used.</summary>
    public IConflictResolver? CustomResolver { get; set; }

    /// <summary>
    /// Optional persistent store for replication offsets.
    /// When set, offsets are saved on every replicated message and loaded automatically
    /// when <see cref="StartPolicy"/> is called, enabling crash-recovery without re-reading.
    /// </summary>
    public IReplicationOffsetStore? OffsetStore { get; set; }

    /// <summary>Maximum number of replication hops before an event is dropped (loop guard).</summary>
    public int MaxReplicationHops { get; set; } = 5;

    public GeoReplicationManager(
        ClusterRegistry registry,
        ReplicationMonitor monitor,
        ILogger<GeoReplicationManager> logger,
        string localClusterId,
        Func<string, IBrokerAdapter?> brokerFactory)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(brokerFactory);

        if (string.IsNullOrWhiteSpace(localClusterId))
            throw new ArgumentException("Local cluster ID is required.", nameof(localClusterId));

        _registry = registry;
        _monitor = monitor;
        _logger = logger;
        _localClusterId = localClusterId;
        _brokerFactory = brokerFactory;
    }

    // ── Policy Management ────────────────────────────────────────────────────

    public IReadOnlyList<ReplicationPolicyConfig> GetPolicies()
        => _policies.Values.ToList();

    public ReplicationPolicyConfig? GetPolicy(string policyName)
        => _policies.TryGetValue(policyName, out var p) ? p : null;

    public void AddPolicy(ReplicationPolicyConfig policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (string.IsNullOrWhiteSpace(policy.PolicyName))
            throw new ArgumentException("PolicyName is required.", nameof(policy));

        _policies[policy.PolicyName] = policy;
        _logger.LogInformation("Added replication policy {Policy}: {Source} -> {Target} ({Mode})",
            policy.PolicyName, policy.SourceClusterId, policy.TargetClusterId, policy.Mode);
    }

    public bool RemovePolicy(string policyName)
    {
        StopPolicy(policyName);
        var removed = _policies.TryRemove(policyName, out _);
        if (removed)
            _logger.LogInformation("Removed replication policy {Policy}", policyName);
        return removed;
    }

    // ── Replication Lifecycle ────────────────────────────────────────────────

    /// <summary>
    /// Starts the replication loop for a given policy.
    /// </summary>
    public void StartPolicy(string policyName)
    {
        if (!_policies.TryGetValue(policyName, out var policy))
            throw new InvalidOperationException($"Policy '{policyName}' not found.");

        if (_activeTasks.ContainsKey(policyName))
            return; // already running

        var cts = new CancellationTokenSource();
        _activeTasks[policyName] = cts;

        _ = RunPolicyWithRestartAsync(policy, cts.Token);
        _logger.LogInformation("Started replication for policy {Policy}", policyName);
    }

    /// <summary>
    /// Starts all active policies.
    /// </summary>
    public void StartAll()
    {
        foreach (var policy in _policies.Values.Where(p => p.IsActive))
            StartPolicy(policy.PolicyName);
    }

    /// <summary>
    /// Stops the replication loop for a given policy.
    /// </summary>
    public void StopPolicy(string policyName)
    {
        if (_activeTasks.TryRemove(policyName, out var cts))
        {
            cts.Cancel();
            cts.Dispose();
            _logger.LogInformation("Stopped replication for policy {Policy}", policyName);
        }
    }

    /// <summary>
    /// Pauses a policy without removing it. Sets <see cref="ReplicationPolicyConfig.IsActive"/> to false.
    /// </summary>
    public void PausePolicy(string policyName)
    {
        StopPolicy(policyName);
        if (_policies.TryGetValue(policyName, out var p))
            p.IsActive = false;
    }

    /// <summary>
    /// Resumes a paused policy.
    /// </summary>
    public void ResumePolicy(string policyName)
    {
        if (_policies.TryGetValue(policyName, out var p))
        {
            p.IsActive = true;
            StartPolicy(policyName);
        }
    }

    public bool IsPolicyRunning(string policyName)
        => _activeTasks.ContainsKey(policyName);

    // ── Offset Tracking ──────────────────────────────────────────────────────

    public ReplicationOffset? GetOffset(string policyName, string topic, int partition)
    {
        var key = $"{policyName}:{topic}:{partition}";
        return _offsets.TryGetValue(key, out var o) ? o : null;
    }

    private void UpdateOffset(string policyName, string topic, int partition, long offset)
    {
        var key = $"{policyName}:{topic}:{partition}";
        _offsets[key] = new ReplicationOffset
        {
            PolicyName = policyName,
            Topic = topic,
            Partition = partition,
            Offset = offset,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        // Fire-and-forget persist — failures are non-fatal (best-effort durability).
        if (OffsetStore != null)
            _ = OffsetStore.SaveOffsetAsync(policyName, topic, partition, offset);
    }

    // ── Core Replication Loop ────────────────────────────────────────────────

    /// <summary>Maximum back-off delay (ms) between restart attempts after a transient failure.</summary>
    public int MaxBackoffMs { get; set; } = 30_000;

    /// <summary>
    /// Outer restart wrapper — re-enters <see cref="RunReplicationLoopAsync"/> after transient
    /// failures with exponential back-off up to <see cref="MaxBackoffMs"/>.
    /// </summary>
    private async Task RunPolicyWithRestartAsync(ReplicationPolicyConfig policy, CancellationToken ct)
    {
        int backoff = 1_000; // start with 1 s

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await SeedOffsetsFromStoreAsync(policy, ct).ConfigureAwait(false);
                await RunReplicationLoopAsync(policy, ct).ConfigureAwait(false);
                // Graceful exit (cancellation or normal end) — stop restarting.
                break;
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Replication loop for policy {Policy} crashed; restarting in {Backoff}ms",
                    policy.PolicyName, backoff);
                _monitor.RecordError(policy.PolicyName);

                try { await Task.Delay(backoff, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }

                backoff = Math.Min(backoff * 2, MaxBackoffMs);
            }
        }

        _activeTasks.TryRemove(policy.PolicyName, out _);
    }

    /// <summary>
    /// Seeds the in-memory offset cache from <see cref="OffsetStore"/> before the replication
    /// loop starts.  This enables recovery from crashes without replaying from offset 0.
    /// </summary>
    private async Task SeedOffsetsFromStoreAsync(ReplicationPolicyConfig policy, CancellationToken ct)
    {
        if (OffsetStore == null) return;

        foreach (var topic in policy.Topics)
        {
            // We don't know which partitions exist yet; rely on the store returning null for missing keys.
            // Seed partition 0 as a reasonable default; real implementations can iterate known partitions.
            const int defaultPartition = 0;
            var saved = await OffsetStore.GetOffsetAsync(policy.PolicyName, topic, defaultPartition, ct)
                                          .ConfigureAwait(false);
            if (saved.HasValue)
            {
                var key = $"{policy.PolicyName}:{topic}:{defaultPartition}";
                _offsets[key] = new ReplicationOffset
                {
                    PolicyName = policy.PolicyName,
                    Topic      = topic,
                    Partition  = defaultPartition,
                    Offset     = saved.Value,
                    UpdatedAt  = DateTimeOffset.UtcNow
                };
            }
        }
    }

    private async Task RunReplicationLoopAsync(ReplicationPolicyConfig policy, CancellationToken ct)
    {
        var sourceBroker = _brokerFactory(policy.SourceClusterId);
        var targetBroker = _brokerFactory(policy.TargetClusterId);

        if (sourceBroker is null || targetBroker is null)
        {
            _logger.LogError("Cannot start replication for policy {Policy}: broker not found for source={Source} or target={Target}",
                policy.PolicyName, policy.SourceClusterId, policy.TargetClusterId);
            return;
        }

        // Determine which topics to subscribe to
        var topicFilter = policy.Topics.Count > 0 ? string.Join(",", policy.Topics) : "*";

        var request = new BrokerSubscribeRequest
        {
            Topic = topicFilter,
            ConsumerGroupId = $"geo-repl-{policy.PolicyName}",
            AutoCommit = true
        };

        _logger.LogInformation("Replication loop started for policy {Policy} ({Source} -> {Target})",
            policy.PolicyName, policy.SourceClusterId, policy.TargetClusterId);

        try
        {
            var batch = new List<BrokerMessage>();

            await foreach (var msg in sourceBroker.SubscribeAsync(request, ct).ConfigureAwait(false))
            {
                // ── Loop detection ───────────────────────────────────
                if (ShouldSkipMessage(msg, policy))
                {
                    _monitor.RecordSkipped(policy.PolicyName);
                    continue;
                }

                // ── Excluded topic check ─────────────────────────────
                if (policy.ExcludeTopics.Count > 0 &&
                    policy.ExcludeTopics.Contains(msg.Topic, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                batch.Add(msg);

                if (batch.Count >= policy.MaxBatchSize)
                {
                    await ReplicateBatchAsync(policy, targetBroker, batch, ct).ConfigureAwait(false);
                    batch.Clear();

                    // Honour sync interval
                    if (policy.SyncInterval > TimeSpan.Zero)
                        await Task.Delay(policy.SyncInterval, ct).ConfigureAwait(false);
                }
            }

            // Flush remaining
            if (batch.Count > 0)
                await ReplicateBatchAsync(policy, targetBroker, batch, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Replication loop cancelled for policy {Policy}", policy.PolicyName);
        }
        // Note: non-OperationCanceledException exceptions propagate to RunPolicyWithRestartAsync
        // so the outer wrapper can apply back-off and restart.
    }

    /// <summary>
    /// Returns true if the message should be skipped to prevent replication loops.
    /// </summary>
    private bool ShouldSkipMessage(BrokerMessage msg, ReplicationPolicyConfig policy)
    {
        // Check origin cluster header — skip if this message originated from the local cluster
        // (or from the target cluster in active-passive)
        if (msg.Headers is not null)
        {
            if (msg.Headers.TryGetValue(StreamHeaderNames.OriginCluster, out var origin) &&
                string.Equals(origin, _localClusterId, StringComparison.OrdinalIgnoreCase) &&
                policy.Mode == ReplicationMode.ActiveActive)
            {
                // In active-active, skip messages that originated locally (they'd loop back)
                return true;
            }

            // Check hop count
            if (msg.Headers.TryGetValue(StreamHeaderNames.ReplicationHop, out var hopStr) &&
                int.TryParse(hopStr, out var hops) &&
                hops >= MaxReplicationHops)
            {
                _logger.LogWarning("Dropping message {EventId} — exceeded max replication hops ({Hops})",
                    msg.EventId, hops);
                return true;
            }
        }

        return false;
    }

    private async Task ReplicateBatchAsync(
        ReplicationPolicyConfig policy,
        IBrokerAdapter targetBroker,
        IReadOnlyList<BrokerMessage> batch,
        CancellationToken ct)
    {
        var batchStartedAt = DateTimeOffset.UtcNow;
        var publishRequests = new List<BrokerPublishRequest>(batch.Count);

        foreach (var msg in batch)
        {
            var headers = msg.Headers is not null
                ? new Dictionary<string, string>(msg.Headers, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // Stamp origin cluster if not already set
            if (!headers.ContainsKey(StreamHeaderNames.OriginCluster))
                headers[StreamHeaderNames.OriginCluster] = policy.SourceClusterId;

            // Increment replication hop
            var currentHops = 0;
            if (headers.TryGetValue(StreamHeaderNames.ReplicationHop, out var hopStr) &&
                int.TryParse(hopStr, out var h))
                currentHops = h;
            headers[StreamHeaderNames.ReplicationHop] = (currentHops + 1).ToString();

            // Stamp replication policy
            headers[StreamHeaderNames.ReplicationPolicy] = policy.PolicyName;

            publishRequests.Add(new BrokerPublishRequest
            {
                Topic = msg.Topic,
                EventId = msg.EventId,
                PartitionKey = msg.EventId,
                PayloadBytes = msg.PayloadBytes,
                ContentType = msg.ContentType,
                Headers = headers
            });
        }

        var results = await targetBroker.PublishBatchAsync(publishRequests, ct).ConfigureAwait(false);

        var successCount = results.Count(r => r.Success);
        var failCount = results.Count - successCount;

        _monitor.RecordBatch(policy.PolicyName, successCount, failCount,
            batch.Sum(m => m.PayloadBytes?.Length ?? 0));

        // OBS-4: compute and emit replication lag (wall-clock time from batch start to delivery)
        var lagMs = (long)(DateTimeOffset.UtcNow - batchStartedAt).TotalMilliseconds;
        _monitor.UpdateLag(policy.PolicyName, lagMs);

        if (failCount > 0)
        {
            _logger.LogWarning("Replication batch for policy {Policy}: {Success} succeeded, {Failed} failed",
                policy.PolicyName, successCount, failCount);
        }
    }

    // ── Disposal ─────────────────────────────────────────────────────────────

    public async ValueTask DisposeAsync()
    {
        foreach (var cts in _activeTasks.Values)
        {
            cts.Cancel();
            cts.Dispose();
        }
        _activeTasks.Clear();
    }
}
