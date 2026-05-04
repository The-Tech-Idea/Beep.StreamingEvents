using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Health event fired when a node transitions between watchdog states.
    /// </summary>
    public sealed class NodeHealthEventArgs : EventArgs
    {
        public string NodeId { get; init; }
        public NodeStatus PreviousStatus { get; init; }
        public NodeStatus NewStatus { get; init; }
        public TimeSpan TimeSinceLastHeartbeat { get; init; }
        public DateTime Timestamp { get; init; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Background health monitor for the cluster.  Uses a three-state model
    /// per node: Alive → Suspect → Dead.  Triggers a failover callback when
    /// a node is declared Dead.
    /// </summary>
    public sealed class BeepStreamingWatchdog : IStreamWatchdog
    {
        // ── State ─────────────────────────────────────────────────────────────

        public bool IsRunning { get; private set; }

        private readonly ClusterMetadataStore _metadata;
        private readonly BeepStreamClusterConfig _config;
        private readonly Func<string, Task> _failoverCallback;
        private IBeepStreamCluster? _cluster;

        private CancellationTokenSource _cts;
        private Task _monitorTask;

        // nodeId → last health snapshot (for IStreamWatchdog compat)
        private readonly ConcurrentDictionary<string, NodeHealthSnapshot> _healthCache = new();

        // IStreamWatchdog events
        public event EventHandler<NodeHealthChangedEventArgs> NodeHealthChanged;
        public event EventHandler<WatchdogAlertEventArgs> AlertRaised;

        // Detailed state-machine events
        public event EventHandler<NodeHealthEventArgs> NodeBecameSuspect;
        public event EventHandler<NodeHealthEventArgs> NodeDeclaredDead;
        public event EventHandler<NodeHealthEventArgs> NodeRecovered;

        // ── Constructor ───────────────────────────────────────────────────────

        public BeepStreamingWatchdog(
            ClusterMetadataStore metadata,
            BeepStreamClusterConfig config,
            Func<string, Task> failoverCallback)
        {
            _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _failoverCallback = failoverCallback ?? throw new ArgumentNullException(nameof(failoverCallback));
        }

        // ── Lifecycle ─────────────────────────────────────────────────────────

        /// <summary>
        /// Starts monitoring using the internally-held metadata store.
        /// The <c>cluster</c> parameter is optional but, when available, lets the watchdog
        /// cache the richer runtime snapshots returned by the node implementations.
        /// </summary>
        public Task StartAsync(IBeepStreamCluster cluster, CancellationToken cancellationToken = default)
        {
            _cluster = cluster;
            return StartAsync(cancellationToken);
        }

        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            if (IsRunning) return Task.CompletedTask;
            IsRunning = true;

            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _monitorTask = MonitorLoopAsync(_cts.Token);

            RaiseAlert(WatchdogAlertSeverity.Info, "Watchdog started.", null);
            return Task.CompletedTask;
        }

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            if (!IsRunning) return;
            IsRunning = false;

            _cts?.Cancel();
            try
            {
                if (_monitorTask != null)
                    await _monitorTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            finally
            {
                _cts?.Dispose();
                _cts = null;
            }

            RaiseAlert(WatchdogAlertSeverity.Info, "Watchdog stopped.", null);
        }

        // ── Health Queries ────────────────────────────────────────────────────

        public IReadOnlyDictionary<string, NodeHealthSnapshot> GetAllHealth()
        {
            return new Dictionary<string, NodeHealthSnapshot>(_healthCache);
        }

        // ── IAsyncDisposable ──────────────────────────────────────────────────

        public async ValueTask DisposeAsync()
        {
            await StopAsync().ConfigureAwait(false);
        }

        // ── Monitor Loop (Alive → Suspect → Dead) ────────────────────────────

        private async Task MonitorLoopAsync(CancellationToken ct)
        {
            var suspectThreshold = _config.SuspectThreshold;
            var deadThreshold = _config.NodeDeadThreshold;

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(_config.HealthCheckInterval, ct).ConfigureAwait(false);

                    var now = DateTime.UtcNow;
                    var nodes = _metadata.GetAllNodes();
                    if (nodes.Count == 0) continue;

                    var runtimeSnapshots = _cluster?.GetHealth().NodeSnapshots
                        .ToDictionary(snapshot => snapshot.NodeId, StringComparer.OrdinalIgnoreCase);

                    foreach (var node in nodes)
                    {
                        if (node.RuntimeStatus == NodeStatus.Dead) continue;

                        var elapsed = now - node.LastHeartbeat;

                        if (elapsed > deadThreshold && node.RuntimeStatus == NodeStatus.Suspect)
                        {
                            // ── Suspect → Dead ──
                            _metadata.UpdateNodeRuntimeStatus(node.NodeId, NodeStatus.Dead);

                            var args = new NodeHealthEventArgs
                            {
                                NodeId = node.NodeId,
                                PreviousStatus = NodeStatus.Suspect,
                                NewStatus = NodeStatus.Dead,
                                TimeSinceLastHeartbeat = elapsed
                            };
                            NodeDeclaredDead?.Invoke(this, args);
                            FireNodeHealthChanged(node.NodeId, NodeStatus.Dead);

                            RaiseAlert(WatchdogAlertSeverity.Critical,
                                $"Node {node.NodeId} declared DEAD (no heartbeat for {elapsed.TotalSeconds:F0}s). Triggering failover.",
                                node.NodeId);

                            try
                            {
                                await _failoverCallback(node.NodeId).ConfigureAwait(false);
                            }
                            catch (Exception ex)
                            {
                                RaiseAlert(WatchdogAlertSeverity.Critical,
                                    $"Failover for node {node.NodeId} failed: {ex.Message}",
                                    node.NodeId);
                            }
                        }
                        else if (elapsed > suspectThreshold && node.RuntimeStatus == NodeStatus.Running)
                        {
                            // ── Alive → Suspect ──
                            _metadata.UpdateNodeRuntimeStatus(node.NodeId, NodeStatus.Suspect);

                            var args = new NodeHealthEventArgs
                            {
                                NodeId = node.NodeId,
                                PreviousStatus = NodeStatus.Running,
                                NewStatus = NodeStatus.Suspect,
                                TimeSinceLastHeartbeat = elapsed
                            };
                            NodeBecameSuspect?.Invoke(this, args);
                            FireNodeHealthChanged(node.NodeId, NodeStatus.Suspect);

                            RaiseAlert(WatchdogAlertSeverity.Warning,
                                $"Node {node.NodeId} is SUSPECT (no heartbeat for {elapsed.TotalSeconds:F0}s).",
                                node.NodeId);
                        }
                        else if (elapsed <= suspectThreshold && node.RuntimeStatus == NodeStatus.Suspect)
                        {
                            // ── Suspect → Alive (recovered) ──
                            _metadata.UpdateNodeRuntimeStatus(node.NodeId, NodeStatus.Running);

                            var args = new NodeHealthEventArgs
                            {
                                NodeId = node.NodeId,
                                PreviousStatus = NodeStatus.Suspect,
                                NewStatus = NodeStatus.Running,
                                TimeSinceLastHeartbeat = elapsed
                            };
                            NodeRecovered?.Invoke(this, args);
                            FireNodeHealthChanged(node.NodeId, NodeStatus.Running);

                            RaiseAlert(WatchdogAlertSeverity.Info,
                                $"Node {node.NodeId} recovered.",
                                node.NodeId);
                        }
                        NodeHealthSnapshot? runtimeSnapshot = null;
                        runtimeSnapshots?.TryGetValue(node.NodeId, out runtimeSnapshot);
                        _healthCache[node.NodeId] = BuildCachedSnapshot(
                            node.NodeId,
                            node.RuntimeStatus,
                            now,
                            runtimeSnapshot);
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    RaiseAlert(WatchdogAlertSeverity.Warning,
                        $"Watchdog monitoring error: {ex.Message}", null);
                }
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private void FireNodeHealthChanged(string nodeId, NodeStatus newStatus)
        {
            NodeHealthChanged?.Invoke(this, new NodeHealthChangedEventArgs
            {
                NodeId = nodeId,
                Snapshot = _healthCache.GetValueOrDefault(nodeId) ?? new NodeHealthSnapshot
                {
                    NodeId = nodeId,
                    Status = newStatus
                },
                WasPreviouslyHealthy = newStatus != NodeStatus.Running
            });
        }

        private void RaiseAlert(WatchdogAlertSeverity severity, string message, string nodeId)
        {
            AlertRaised?.Invoke(this, new WatchdogAlertEventArgs
            {
                AlertId = Guid.NewGuid().ToString("N")[..12],
                Severity = severity,
                Message = message,
                NodeId = nodeId
            });
        }

        private static NodeHealthSnapshot BuildCachedSnapshot(
            string nodeId,
            NodeStatus status,
            DateTime timestamp,
            NodeHealthSnapshot? runtimeSnapshot)
        {
            if (runtimeSnapshot is null)
            {
                return new NodeHealthSnapshot
                {
                    NodeId = nodeId,
                    Status = status,
                    Timestamp = timestamp
                };
            }

            return new NodeHealthSnapshot
            {
                NodeId = runtimeSnapshot.NodeId,
                Status = status,
                Timestamp = timestamp,
                Uptime = runtimeSnapshot.Uptime,
                TopicCount = runtimeSnapshot.TopicCount,
                TotalMessagesIn = runtimeSnapshot.TotalMessagesIn,
                TotalMessagesOut = runtimeSnapshot.TotalMessagesOut,
                IngressBytes = runtimeSnapshot.IngressBytes,
                EgressBytes = runtimeSnapshot.EgressBytes,
                PendingMessages = runtimeSnapshot.PendingMessages,
                StoredBytes = runtimeSnapshot.StoredBytes,
                DiskCapacityBytes = runtimeSnapshot.DiskCapacityBytes,
                DiskFreeBytes = runtimeSnapshot.DiskFreeBytes,
                ActiveConsumerGroups = runtimeSnapshot.ActiveConsumerGroups,
                ErrorMessage = runtimeSnapshot.ErrorMessage
            };
        }
    }
}
