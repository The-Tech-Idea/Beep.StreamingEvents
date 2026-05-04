using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Multi-node streaming cluster. Orchestrates the full lifecycle: startup,
    /// node join/failure/removal, partition assignment, replication, consumer
    /// groups, and graceful shutdown.
    /// </summary>
    public sealed partial class BeepStreamingCluster : IBeepStreamCluster, IAsyncDisposable
    {
        // ── State ─────────────────────────────────────────────────────────────

        public string ClusterId { get; }
        public BeepStreamClusterConfig Config { get; }
        public ClusterStatus Status { get; private set; } = ClusterStatus.Offline;

        private readonly ConcurrentDictionary<string, BeepStreamingNode> _nodes = new();
        private readonly Func<BeepStreamNodeConfig, IStreamNodeCoordinator> _coordinatorFactory;

        // Phase 1-3 infrastructure
        private ClusterMetadataStore _metadata;
        private PartitionAssigner _assigner;
        private GroupRebalanceProtocol _rebalanceProtocol;
        private ClusterController _controller;

        // Per-node replication (nodeId → manager/fetcher)
        private readonly ConcurrentDictionary<string, ReplicationManager> _replicationManagers = new();
        private readonly ConcurrentDictionary<string, ReplicaFetcher> _replicaFetchers = new();
        private readonly ConcurrentDictionary<string, ConsumerGroupCoordinator> _groupCoordinators = new();

        // Watchdog
        private BeepStreamingWatchdog _watchdog;

        /// <summary>The cluster's health watchdog, or null if not yet started.</summary>
        public IStreamWatchdog Watchdog => _watchdog;

        // Router
        private ClusterRouter _router;

        // Leader election for controller
        private readonly ILeaderElection _leaderElection;

        public string ControllerId => _controller?.InstanceId;
        public bool IsControllerActive => _controller?.IsActiveController ?? false;
        public int NodeCount => _nodes.Count;
        public ClusterMetadata Metadata => _metadata?.GetSnapshot() ?? new ClusterMetadata { ClusterId = ClusterId };

        public IReadOnlyList<IBeepStreamNode> Nodes => _nodes.Values.ToList<IBeepStreamNode>();

        public event EventHandler<ClusterTopologyChangedEventArgs> TopologyChanged;

        // ── Constructors ──────────────────────────────────────────────────────

        public BeepStreamingCluster(
            BeepStreamClusterConfig config,
            Func<BeepStreamNodeConfig, EventStreamingCoordinator> coordinatorFactory,
            ILeaderElection leaderElection = null)
            : this(
                config,
                nodeConfig => (IStreamNodeCoordinator)coordinatorFactory(nodeConfig),
                leaderElection)
        {
        }

        /// <summary>
        /// Create a multi-node cluster with a custom node-coordinator factory.
        /// This keeps cluster composition independent from the concrete
        /// <see cref="EventStreamingCoordinator"/> type.
        /// </summary>
        public BeepStreamingCluster(
            BeepStreamClusterConfig config,
            Func<BeepStreamNodeConfig, IStreamNodeCoordinator> coordinatorFactory,
            ILeaderElection leaderElection = null)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            _coordinatorFactory = coordinatorFactory ?? throw new ArgumentNullException(nameof(coordinatorFactory));
            _leaderElection = leaderElection;
            ClusterId = Config.ClusterId ?? $"cluster-{Guid.NewGuid().ToString("N")[..8]}";
        }

        // ── Startup Sequence ──────────────────────────────────────────────────

        public async Task StartAsync(CancellationToken cancellationToken = default)
        {
            if (Status == ClusterStatus.Running) return;
            Status = ClusterStatus.Initializing;

            // 1. Validate config
            if (Config.InitialNodes.Count < Config.MinNodes && Config.InitialNodes.Count > 0)
                throw new InvalidOperationException(
                    $"Cluster requires at least {Config.MinNodes} nodes but only {Config.InitialNodes.Count} configured.");

            // 2-4. Create metadata store, assigner, rebalance protocol
            _metadata = new ClusterMetadataStore();
            _assigner = new PartitionAssigner();
            _rebalanceProtocol = new GroupRebalanceProtocol();

            // 5. Create controller
            if (_leaderElection != null)
            {
                _controller = new ClusterController(
                    _leaderElection, _metadata, _assigner, Config,
                    $"{ClusterId}-controller");
                await _controller.StartAsync(cancellationToken).ConfigureAwait(false);
            }

            // 6-7. Create and start initial nodes
            foreach (var nodeConfig in Config.InitialNodes)
            {
                await AddNodeInternalAsync(nodeConfig, isStartup: true, cancellationToken).ConfigureAwait(false);
            }

            // If no initial nodes, create a default single node
            if (_nodes.IsEmpty)
            {
                await AddNodeInternalAsync(new BeepStreamNodeConfig(), isStartup: true, cancellationToken)
                    .ConfigureAwait(false);
            }

            // 8. Run initial partition assignment
            await RunFullRebalanceAsync(RebalanceReason.Manual, cancellationToken).ConfigureAwait(false);

            // 9-10. Start replication on each node
            foreach (var node in _nodes.Values)
            {
                StartReplicationForNode(node);
            }

            // 11. Start consumer group coordinators on broker nodes
            foreach (var node in _nodes.Values.Where(IsBrokerNode))
            {
                await StartGroupCoordinatorOnNode(node, cancellationToken).ConfigureAwait(false);
            }

            // 12. Create router
            _router = new ClusterRouter(_metadata, _nodes, _groupCoordinators);

            // 13. Start watchdog
            _watchdog = new BeepStreamingWatchdog(
                _metadata, Config,
                nodeId => HandleNodeFailureAsync(nodeId, CancellationToken.None));
            await _watchdog.StartAsync(this, cancellationToken).ConfigureAwait(false);

            // 13. Running
            Status = ClusterStatus.Running;
        }

        // ── Node Join (runtime) ───────────────────────────────────────────────

        public async Task<IBeepStreamNode> AddNodeAsync(BeepStreamNodeConfig config, CancellationToken cancellationToken = default)
        {
            if (Status != ClusterStatus.Running && Status != ClusterStatus.Degraded)
                throw new InvalidOperationException($"Cannot add nodes while cluster is {Status}.");

            var node = await AddNodeInternalAsync(config, isStartup: false, cancellationToken)
                .ConfigureAwait(false);

            // Rebalance with new node
            await RunFullRebalanceAsync(RebalanceReason.NodeJoined, cancellationToken).ConfigureAwait(false);

            // Start replication for new node
            StartReplicationForNode(node);

            // If broker, may get consumer group coordinator
            if (IsBrokerNode(node))
            {
                await StartGroupCoordinatorOnNode(node, cancellationToken).ConfigureAwait(false);
            }

            TopologyChanged?.Invoke(this, new ClusterTopologyChangedEventArgs
            {
                ClusterId = ClusterId,
                Reason = $"Node {node.NodeId} joined",
                AddedNodeIds = new[] { node.NodeId }
            });

            return node;
        }

        // ── Node Failure (detected by watchdog) ──────────────────────────────

        public async Task HandleNodeFailureAsync(string nodeId, CancellationToken cancellationToken)
        {
            if (!_nodes.TryGetValue(nodeId, out var deadNode)) return;

            await StopNodeHeartbeatAsync(nodeId).ConfigureAwait(false);

            // 1. Mark controller-owned membership as faulted. Runtime projection remains separate.
            if (_controller is null)
            {
                _metadata.UpdateNodeMembershipState(nodeId, NodeMembershipState.Faulted);
                _metadata.UpdateNodeRuntimeStatus(nodeId, NodeStatus.Dead);
            }

            deadNode.MembershipState = NodeMembershipState.Faulted;

            // 2-3. Reassign partitions from dead node
            if (_controller != null)
            {
                await _controller.HandleNodeFailureAsync(nodeId, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                // Manual reassignment without controller
                var currentAssignments = _metadata.GetNodeAssignments(nodeId);
                if (currentAssignments.Count > 0)
                {
                    var remainingBrokers = _metadata.GetAvailableBrokerNodes()
                        .Where(n => n.NodeId != nodeId)
                        .ToList();

                    if (remainingBrokers.Count > 0)
                    {
                        var allAssignments = _metadata.GetAllAssignments();
                        var newAssignments = _assigner.ReassignOnNodeFailure(
                            allAssignments, nodeId, remainingBrokers, Config.Replication);

                        _metadata.SetPartitionAssignments(newAssignments);
                    }
                }

                // Reassign consumer groups from dead node
                _metadata.ReassignGroupsFromNode(nodeId);
            }

            // 4. Stop replication for dead node
            StopReplicationForNode(nodeId);
            StopGroupCoordinatorOnNode(nodeId);

            // 5. Apply assignments to live nodes
            ApplyPartitionAssignmentsToNodes();

            // 6. Restart replication on affected nodes
            foreach (var node in _nodes.Values.Where(n => n.NodeId != nodeId && n.Status == NodeStatus.Running))
            {
                StopReplicationForNode(node.NodeId);
                StartReplicationForNode(node);
            }

            UpdateClusterStatus();

            TopologyChanged?.Invoke(this, new ClusterTopologyChangedEventArgs
            {
                ClusterId = ClusterId,
                Reason = $"Node {nodeId} failed — partitions reassigned",
                RemovedNodeIds = new[] { nodeId }
            });
        }

        // ── Node Removal (graceful) ──────────────────────────────────────────

        public async Task RemoveNodeAsync(string nodeId, CancellationToken cancellationToken = default)
        {
            if (!_nodes.TryGetValue(nodeId, out var node))
                throw new InvalidOperationException($"Node '{nodeId}' not found in cluster.");

            await DrainAndStopNodeAsync(node, permanentLeave: true, cancellationToken).ConfigureAwait(false);

            node.StatusChanged -= OnNodeStatusChanged;
            _nodes.TryRemove(nodeId, out _);
            await node.DisposeAsync().ConfigureAwait(false);

            // 6. Rebalance remaining
            if (_nodes.Count > 0)
            {
                await RunFullRebalanceAsync(RebalanceReason.NodeLeft, cancellationToken).ConfigureAwait(false);
            }

            UpdateClusterStatus();

            TopologyChanged?.Invoke(this, new ClusterTopologyChangedEventArgs
            {
                ClusterId = ClusterId,
                Reason = $"Node {nodeId} removed gracefully",
                RemovedNodeIds = new[] { nodeId }
            });
        }

        // ── Rebalance ─────────────────────────────────────────────────────────

        public async Task RebalanceAsync(CancellationToken cancellationToken = default)
        {
            await RunFullRebalanceAsync(RebalanceReason.Manual, cancellationToken).ConfigureAwait(false);
        }

        private async Task RunFullRebalanceAsync(RebalanceReason reason, CancellationToken ct)
        {
            var prevStatus = Status;
            if (Status == ClusterStatus.Running) Status = ClusterStatus.Rebalancing;

            if (_controller != null)
            {
                await _controller.TriggerRebalanceAsync(reason, ct).ConfigureAwait(false);
            }
            else
            {
                // Manual rebalance without controller
                var topics = _metadata.GetAllTopics();
                var brokerNodes = _metadata.GetAvailableBrokerNodes();

                if (topics.Count > 0 && brokerNodes.Count > 0)
                {
                    var assignments = _assigner.AssignAll(
                        topics, brokerNodes, Config.Replication, Config.DefaultAssignmentStrategy);
                    _metadata.SetPartitionAssignments(assignments);
                }
            }

            ApplyPartitionAssignmentsToNodes();

            if (prevStatus == ClusterStatus.Running || prevStatus == ClusterStatus.Rebalancing)
                Status = ClusterStatus.Running;

            UpdateClusterStatus();
        }

        // ── Health ────────────────────────────────────────────────────────────

        public ClusterHealthSnapshot GetHealth()
        {
            var snapshot = _nodes.Values.ToList();
            var nodeSnapshots = snapshot.Select(n => n.GetHealth()).ToList();
            int faulted = nodeSnapshots.Count(s => s.Status == NodeStatus.Faulted);

            return new ClusterHealthSnapshot
            {
                ClusterId = ClusterId,
                Status = Status,
                TotalNodes = snapshot.Count,
                HealthyNodes = snapshot.Count - faulted,
                FaultedNodes = faulted,
                NodeSnapshots = nodeSnapshots
            };
        }

        // ── Cluster-level Pub/Sub (via Router) ──────────────────────────

        public Task<PublishResult> PublishAsync<TPayload>(EventEnvelope<TPayload> envelope, CancellationToken cancellationToken = default)
        {
            if (_router != null)
                return _router.PublishAsync(envelope, cancellationToken: cancellationToken);

            var node = GetLeaderNodeForTopic(envelope.Topic);
            return node.CoordinatorCore.PublishAsync(envelope, cancellationToken);
        }

        public async IAsyncEnumerable<ReceivedEvent<TPayload>> ConsumeAsync<TPayload>(
            string topic,
            string consumerGroup,
            StreamRetryPolicy retryPolicy = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var node = GetLeaderNodeForTopic(topic);

            var subscription = new SubscriptionDescriptor
            {
                TopicName = topic,
                GroupPolicy = new ConsumerGroupPolicy { GroupId = consumerGroup }
            };

            await foreach (var received in node.CoordinatorCore.StreamAsync<TPayload>(
                subscription, cancellationToken: cancellationToken).ConfigureAwait(false))
            {
                yield return received;
            }
        }

        public ClusterMetadata GetMetadata()
        {
            return _metadata?.GetSnapshot() ?? new ClusterMetadata
            {
                ClusterId = ClusterId,
                NodeRoles = _nodes.Values.ToDictionary(n => n.NodeId, n => n.Role),
                MetadataVersion = 0
            };
        }

        /// <summary>Returns all consumer groups known across every coordinator in this cluster.</summary>
        public IReadOnlyList<ClusterConsumerGroupInfo> GetAllConsumerGroups()
        {
            var results = new List<ClusterConsumerGroupInfo>();
            foreach (var coordinator in _groupCoordinators.Values)
                results.AddRange(coordinator.GetAllGroups());
            return results;
        }

        // ── Graceful Shutdown ─────────────────────────────────────────────────

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            if (Status == ClusterStatus.Stopped || Status == ClusterStatus.Offline) return;
            Status = ClusterStatus.ShuttingDown;

            // 1. Stop watchdog
            if (_watchdog != null) await _watchdog.DisposeAsync().ConfigureAwait(false);

            // 2. Stop all consumer group coordinators
            foreach (var kvp in _groupCoordinators)
            {
                await kvp.Value.DisposeAsync().ConfigureAwait(false);
            }
            _groupCoordinators.Clear();

            // 3. Stop all replica fetchers
            foreach (var kvp in _replicaFetchers)
            {
                await kvp.Value.DisposeAsync().ConfigureAwait(false);
            }
            _replicaFetchers.Clear();

            // 4. Stop all replication managers
            foreach (var kvp in _replicationManagers)
            {
                await kvp.Value.DisposeAsync().ConfigureAwait(false);
            }
            _replicationManagers.Clear();

            await StopAllNodeHeartbeatsAsync().ConfigureAwait(false);

            // 5. Stop all node coordinators
            await StopNodesForClusterShutdownAsync(cancellationToken).ConfigureAwait(false);

            // 6. Stop controller
            if (_controller != null) await _controller.DisposeAsync().ConfigureAwait(false);

            Status = ClusterStatus.Stopped;
        }

        // ── IAsyncDisposable ──────────────────────────────────────────────────

        public async ValueTask DisposeAsync()
        {
            if (Status != ClusterStatus.Stopped && Status != ClusterStatus.Offline)
            {
                await StopAsync().ConfigureAwait(false);
            }

            foreach (var node in _nodes.Values)
            {
                await node.DisposeAsync().ConfigureAwait(false);
            }
            _nodes.Clear();
        }

        // ── Internal: Node Creation ───────────────────────────────────────────

        private async Task<BeepStreamingNode> AddNodeInternalAsync(
            BeepStreamNodeConfig config, bool isStartup, CancellationToken cancellationToken)
        {
            config ??= new BeepStreamNodeConfig();

            var coordinator = _coordinatorFactory(config);
            var node = new BeepStreamingNode(coordinator, config);
            node.ClusterId = ClusterId;
            await node.StartAsync(cancellationToken).ConfigureAwait(false);

            node.StatusChanged += OnNodeStatusChanged;
            _nodes[node.NodeId] = node;

            var registration = new NodeRegistration
            {
                NodeId = node.NodeId,
                ClusterId = ClusterId,
                Role = node.Role,
                RuntimeStatus = NodeStatus.Running,
                MembershipState = NodeMembershipState.Joining,
                RegisteredAt = DateTime.UtcNow,
                LastHeartbeat = DateTime.UtcNow
            };

            if (_controller != null)
            {
                await _controller.RegisterNodeAsync(registration, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                _metadata.RegisterNode(registration);
                _metadata.UpdateNodeMembershipState(
                    registration.NodeId,
                    NodeMembershipState.Active,
                    registration.Incarnation);
                _metadata.UpdateNodeHeartbeat(
                    registration.NodeId,
                    registration.Incarnation,
                    DateTime.UtcNow);
            }

            node.ApplyMembership(registration);
            await StartNodeHeartbeatAsync(node).ConfigureAwait(false);

            return node;
        }

        // ── Internal: Replication Wiring ──────────────────────────────────────

        private void StartReplicationForNode(BeepStreamingNode node)
        {
            // Replication Manager: for partitions where this node is LEADER
            var leaderAssignments = _metadata.GetNodeAssignments(node.NodeId)
                .Where(a => a.LeaderNodeId == node.NodeId && a.ReplicaNodeIds.Count > 0);

            if (leaderAssignments.Any())
            {
                ReplicaWriteDelegate writeDelegate = async (followerId, topic, partition, messages, ct) =>
                {
                    // Write to follower's coordinator via its broker
                    if (_nodes.TryGetValue(followerId, out var followerNode))
                    {
                        try
                        {
                            foreach (var msg in messages)
                            {
                                await followerNode.CoordinatorCore.PublishAsync(
                                    new EventEnvelope<object>
                                    {
                                        Topic = topic,
                                        Payload = msg,
                                        EventId = Guid.NewGuid().ToString("N")
                                    }, ct).ConfigureAwait(false);
                            }
                            return true;
                        }
                        catch { return false; }
                    }
                    return false;
                };

                var manager = new ReplicationManager(
                    _metadata, writeDelegate, Config.Replication, node.NodeId);
                manager.StartAsync().ConfigureAwait(false);
                _replicationManagers[node.NodeId] = manager;
            }

            // Replica Fetcher: for partitions where this node is FOLLOWER
            var followerAssignments = _metadata.GetNodeAssignments(node.NodeId)
                .Where(a => a.ReplicaNodeIds.Contains(node.NodeId));

            if (followerAssignments.Any())
            {
                ReplicaReadDelegate readDelegate = async (leaderNodeId, topic, partition, fromOffset, maxCount, ct) =>
                {
                    // In this in-process model, return empty — real implementation
                    // would read from leader's storage provider
                    await Task.CompletedTask;
                    return (IReadOnlyList<StoredMessage>)Array.Empty<StoredMessage>();
                };

                LocalStorageWriteDelegate storageWrite = async (topic, partition, messages, ct) =>
                {
                    await Task.CompletedTask;
                    return (long)messages.Count;
                };

                var fetcher = new ReplicaFetcher(_metadata, readDelegate, storageWrite, node.NodeId);
                fetcher.StartAsync().ConfigureAwait(false);
                _replicaFetchers[node.NodeId] = fetcher;
            }
        }

        private void StopReplicationForNode(string nodeId)
        {
            if (_replicationManagers.TryRemove(nodeId, out var mgr))
                mgr.DisposeAsync().AsTask().ConfigureAwait(false);
            if (_replicaFetchers.TryRemove(nodeId, out var fetcher))
                fetcher.DisposeAsync().AsTask().ConfigureAwait(false);
        }

        // ── Internal: Consumer Group Coordinators ─────────────────────────────
        // NOTE (R3-P2-04): Two maps track group coordinators:
        //   _groupCoordinators (this class): nodeId → ConsumerGroupCoordinator (live instances)
        //   ClusterMetadataStore._groupCoordinators: groupId → nodeId (topology metadata)
        // Writes must update BOTH maps atomically: metadata store first, then local instance map.

        private async Task StartGroupCoordinatorOnNode(BeepStreamingNode node, CancellationToken ct)
        {
            var coordinator = new ConsumerGroupCoordinator(_metadata, _rebalanceProtocol, node.NodeId);
            await coordinator.StartAsync(Config, ct).ConfigureAwait(false);
            _groupCoordinators[node.NodeId] = coordinator;
        }

        private void StopGroupCoordinatorOnNode(string nodeId)
        {
            if (_groupCoordinators.TryRemove(nodeId, out var gc))
                gc.DisposeAsync().AsTask().ConfigureAwait(false);
        }

        // ── Internal: Assignment Application ──────────────────────────────────

        private void ApplyPartitionAssignmentsToNodes()
        {
            // Clear all existing assignments
            foreach (var node in _nodes.Values)
            {
                node.RevokeAllPartitions();
            }

            // Apply assignments from metadata
            foreach (var node in _nodes.Values)
            {
                var assignments = _metadata.GetNodeAssignments(node.NodeId);
                foreach (var assignment in assignments)
                {
                    node.AssignPartitions(assignment.Topic, new[] { assignment.Partition });
                }
            }
        }

        // ── Internal: Status & Routing ────────────────────────────────────────

        private void OnNodeStatusChanged(object sender, NodeStatusChangedEventArgs e)
        {
            if (e.CurrentStatus == NodeStatus.Faulted && Config.EnableAutoFailover)
            {
                UpdateClusterStatus();
            }
        }

        private void UpdateClusterStatus()
        {
            if (Status == ClusterStatus.ShuttingDown || Status == ClusterStatus.Stopped) return;

            var snapshot = _nodes.Values.ToList();
            if (snapshot.Count == 0) { Status = ClusterStatus.Stopped; return; }

            bool anyFaulted = snapshot.Any(n => n.Status == NodeStatus.Faulted || n.Status == NodeStatus.Dead);
            bool allRunning = snapshot.All(n => n.Status == NodeStatus.Running);

            if (allRunning) Status = ClusterStatus.Running;
            else if (anyFaulted) Status = ClusterStatus.Degraded;
        }

        private BeepStreamingNode GetLeaderNodeForTopic(string topic)
        {
            // Try to find the leader for partition 0 of this topic
            if (_metadata != null)
            {
                var assignments = _metadata.GetTopicAssignments(topic);
                if (assignments.Count > 0)
                {
                    var leader = assignments[0].LeaderNodeId;
                    if (leader != null && _nodes.TryGetValue(leader, out var leaderNode)
                        && leaderNode.Status == NodeStatus.Running)
                    {
                        return leaderNode;
                    }
                }
            }

            // Fallback: any running node
            var running = _nodes.Values.FirstOrDefault(n => n.Status == NodeStatus.Running);
            if (running != null) return running;
            if (_nodes.Count > 0) return _nodes.Values.First();

            throw new InvalidOperationException("No nodes available in the cluster.");
        }

        private static bool IsBrokerNode(BeepStreamingNode node)
        {
            return node.Role == NodeRole.Broker || node.Role == NodeRole.ControllerBroker;
        }
    }
}
