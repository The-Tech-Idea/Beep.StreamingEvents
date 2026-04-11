using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    // RebalanceCompletedEventArgs, NodeFailoverEventArgs → EngineModels.cs

    // ══════════════════════════════════════════════════════════════════════════
    // ClusterController
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// The cluster brain. Elected via <see cref="ILeaderElection"/>,
    /// the active controller manages metadata, monitors heartbeats,
    /// triggers rebalances, and handles node failover.
    /// </summary>
    public sealed partial class ClusterController : IAsyncDisposable
    {
        private const string ControllerResourceName = "BeepClusterController";
        private static readonly TimeSpan LeadershipTtl = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan LeadershipRenewInterval = TimeSpan.FromSeconds(10);

        // ── Dependencies ─────────────────────────────────────────────────

        private readonly ILeaderElection _leaderElection;
        private readonly PartitionAssigner _assigner;
        private readonly BeepStreamClusterConfig _config;
        private readonly ILogger<ClusterController>? _logger;
        private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;

        // ── State ────────────────────────────────────────────────────────

        public string InstanceId { get; }
        public bool IsActiveController { get; private set; }
        public ClusterMetadataStore Metadata { get; }

        private CancellationTokenSource _cts;
        private Task _heartbeatMonitorTask;
        private Task _leadershipRenewalTask;
        private bool _running;

        // ── Events ───────────────────────────────────────────────────────

        public event EventHandler<RebalanceCompletedEventArgs> RebalanceCompleted;
        public event EventHandler<NodeFailoverEventArgs> NodeFailoverCompleted;

        // ── Constructor ──────────────────────────────────────────────────

        public ClusterController(
            ILeaderElection leaderElection,
            ClusterMetadataStore metadata,
            PartitionAssigner assigner,
            BeepStreamClusterConfig config,
            string instanceId,
            ILogger<ClusterController>? logger = null,
            Func<TimeSpan, CancellationToken, Task>? delayAsync = null)
        {
            _leaderElection = leaderElection ?? throw new ArgumentNullException(nameof(leaderElection));
            Metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
            _assigner = assigner ?? throw new ArgumentNullException(nameof(assigner));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            InstanceId = instanceId ?? throw new ArgumentNullException(nameof(instanceId));
            _logger = logger;
            _delayAsync = delayAsync ?? Task.Delay;
        }

        // ── Lifecycle ────────────────────────────────────────────────────

        public async Task StartAsync(CancellationToken cancellationToken = default)
        {
            if (_running) return;
            _running = true;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            // Attempt to become controller
            IsActiveController = await _leaderElection
                .TryBecomeLeaderAsync(ControllerResourceName, InstanceId, LeadershipTtl, _cts.Token)
                .ConfigureAwait(false);

            if (IsActiveController)
            {
                _heartbeatMonitorTask = RunHeartbeatMonitorAsync(_cts.Token);
                _leadershipRenewalTask = RunLeadershipRenewalAsync(_cts.Token);
            }
            else
            {
                // Standby — watch for leadership changes
                _heartbeatMonitorTask = WatchLeadershipAsync(_cts.Token);
                _leadershipRenewalTask = Task.CompletedTask;
            }
        }

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            if (!_running) return;
            _running = false;

            _cts?.Cancel();

            try
            {
                if (_heartbeatMonitorTask != null)
                    await _heartbeatMonitorTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }

            try
            {
                if (_leadershipRenewalTask != null)
                    await _leadershipRenewalTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }

            if (IsActiveController)
            {
                await _leaderElection
                    .ResignAsync(ControllerResourceName, InstanceId, cancellationToken)
                    .ConfigureAwait(false);
                IsActiveController = false;
            }

            _cts?.Dispose();
            _cts = null;
        }

        // ── Node Management ──────────────────────────────────────────────

        public Task DeregisterNodeAsync(string nodeId, CancellationToken cancellationToken = default)
        {
            Metadata.DeregisterNode(nodeId);
            Metadata.RemoveNodeFromAssignments(nodeId);
            Metadata.ReassignGroupsFromNode(nodeId);
            return Task.CompletedTask;
        }

        // ── Topic Management ─────────────────────────────────────────────

        public async Task CreateTopicAsync(
            string topicName,
            int partitionCount,
            int replicationFactor,
            CancellationToken cancellationToken = default)
        {
            Metadata.RegisterTopic(topicName, partitionCount, replicationFactor);

            // Assign partitions for this new topic
            var newTopicMeta = new List<ClusterTopicMetadata>
            {
                new ClusterTopicMetadata
                {
                    TopicName = topicName,
                    PartitionCount = partitionCount,
                    ReplicationFactor = replicationFactor
                }
            };

            var brokers = Metadata.GetAvailableBrokerNodes();

            if (brokers.Count > 0)
            {
                var assignments = _assigner.AssignAll(
                    newTopicMeta, brokers, _config.Replication, _config.DefaultAssignmentStrategy);
                Metadata.SetPartitionAssignments(assignments);
            }
        }

        public Task DeleteTopicAsync(string topicName, CancellationToken cancellationToken = default)
        {
            Metadata.DeregisterTopic(topicName);
            return Task.CompletedTask;
        }

        // ── Rebalance ────────────────────────────────────────────────────

        public Task TriggerRebalanceAsync(RebalanceReason reason, CancellationToken cancellationToken = default)
        {
            var topics = Metadata.GetAllTopics();
            var brokers = Metadata.GetAvailableBrokerNodes();

            if (brokers.Count == 0 || topics.Count == 0)
                return Task.CompletedTask;

            var newAssignments = _assigner.AssignAll(
                topics, brokers, _config.Replication, _config.DefaultAssignmentStrategy);

            // Count moved partitions
            int moved = 0;
            foreach (var na in newAssignments)
            {
                var current = Metadata.GetPartitionAssignment(na.Topic, na.Partition);
                if (current == null || current.LeaderNodeId != na.LeaderNodeId)
                    moved++;
            }

            Metadata.SetPartitionAssignments(newAssignments);

            RebalanceCompleted?.Invoke(this, new RebalanceCompletedEventArgs
            {
                Reason = reason,
                PartitionsMoved = moved,
                NewMetadataVersion = Metadata.Version
            });

            return Task.CompletedTask;
        }

        // ── Query ────────────────────────────────────────────────────────

        public ClusterMetadata GetMetadata() => Metadata.GetSnapshot();

        // ── Background: Heartbeat monitoring ─────────────────────────────

        private async Task RunHeartbeatMonitorAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await _delayAsync(_config.HealthCheckInterval, ct).ConfigureAwait(false);

                    var allNodes = Metadata.GetAllNodes();
                    var now = DateTime.UtcNow;

                    foreach (var node in allNodes)
                    {
                        if (node.MembershipState is NodeMembershipState.Stopped or NodeMembershipState.Removed)
                            continue;

                        var silence = now - node.LastHeartbeat;

                        if (silence > _config.NodeDeadThreshold && node.MembershipState != NodeMembershipState.Faulted)
                        {
                            // Node is dead → failover
                            Metadata.MarkNodeFaulted(node.NodeId, node.Incarnation);
                            await HandleNodeFailureAsync(node.NodeId, ct).ConfigureAwait(false);
                        }
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    _logger?.LogWarning(
                        ex,
                        "Cluster controller heartbeat monitor failed; retrying after {HealthCheckInterval}.",
                        _config.HealthCheckInterval);
                }
            }
        }

        public Task HandleNodeFailureAsync(string deadNodeId, CancellationToken ct)
        {
            if (!_config.EnableAutoFailover) return Task.CompletedTask;

            var currentAssignments = Metadata.GetNodeAssignments(deadNodeId);
            if (currentAssignments.Count == 0) return Task.CompletedTask;

            // Get ALL assignments to compute full failover
            var allAssignments = new List<ClusterPartitionAssignment>();
            foreach (var topic in Metadata.GetAllTopics())
                allAssignments.AddRange(Metadata.GetTopicAssignments(topic.TopicName));

            var remainingBrokers = Metadata.GetAvailableBrokerNodes()
                .Where(n => n.NodeId != deadNodeId)
                .ToList();

            var newAssignments = _assigner.ReassignOnNodeFailure(
                allAssignments, deadNodeId, remainingBrokers, _config.Replication);

            Metadata.SetPartitionAssignments(newAssignments);

            // Reassign consumer groups
            var groupsBefore = Metadata.GetGroupsCoordinatedBy(deadNodeId);
            Metadata.ReassignGroupsFromNode(deadNodeId);

            NodeFailoverCompleted?.Invoke(this, new NodeFailoverEventArgs
            {
                FailedNodeId = deadNodeId,
                PartitionsReassigned = currentAssignments.Count,
                ConsumerGroupsReassigned = groupsBefore.Count
            });

            return Task.CompletedTask;
        }

        // ── Background: Leadership renewal ───────────────────────────────

        private async Task RunLeadershipRenewalAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await _delayAsync(LeadershipRenewInterval, ct).ConfigureAwait(false);

                    var renewed = await _leaderElection
                        .RenewLeadershipAsync(ControllerResourceName, InstanceId, LeadershipTtl, ct)
                        .ConfigureAwait(false);

                    if (!renewed)
                    {
                        // Lost leadership
                        IsActiveController = false;
                        return;
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    _logger?.LogWarning(
                        ex,
                        "Cluster controller leadership renewal failed; retrying after {LeadershipRenewInterval}.",
                        LeadershipRenewInterval);
                }
            }
        }

        // ── Background: Standby leadership watcher ───────────────────────

        private async Task WatchLeadershipAsync(CancellationToken ct)
        {
            try
            {
                await foreach (var change in _leaderElection
                    .WatchLeadershipAsync(ControllerResourceName, ct)
                    .ConfigureAwait(false))
                {
                    if (change.NewState == LeadershipState.Leading &&
                        change.LeaderId == InstanceId)
                    {
                        // We became controller
                        IsActiveController = true;
                        _heartbeatMonitorTask = RunHeartbeatMonitorAsync(ct);
                        _leadershipRenewalTask = RunLeadershipRenewalAsync(ct);
                        return;
                    }
                }
            }
            catch (OperationCanceledException) { }
        }

        // ── IAsyncDisposable ─────────────────────────────────────────────

        public async ValueTask DisposeAsync()
        {
            await StopAsync().ConfigureAwait(false);
        }
    }
}
