using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Thin cluster-aware wrapper around the coordinator contract used by the engine.
    /// The coordinator owns all pub/sub, interceptor pipeline, health, and admin logic.
    /// The node adds: identity, lifecycle status, role, and partition assignment tracking.
    /// </summary>
    public sealed partial class BeepStreamingNode : IBeepStreamNode
    {
        // ── State ─────────────────────────────────────────────────────────────

        private readonly IStreamNodeCoordinator _coordinator;
        private readonly ConcurrentDictionary<string, List<int>> _assignedPartitions = new();
        private NodeStatus _status = NodeStatus.Created;
        private DateTime _startedAt;

        // ── Public properties ─────────────────────────────────────────────────

        public string NodeId { get; }
        public NodeStatus Status => _status;
        public NodeRole Role { get; internal set; }
        public BeepStreamNodeConfig Config { get; }

        /// <summary>
        /// The underlying coordinator that owns pub/sub, pipeline, and health.
        /// Exposed on the concrete class only (not on <see cref="IBeepStreamNode"/>)
        /// to avoid a circular reference between the models and engine assemblies.
        /// </summary>
        public EventStreamingCoordinator Coordinator => _coordinator as EventStreamingCoordinator
            ?? throw new InvalidOperationException("Concrete coordinator access is only available when the node was created with EventStreamingCoordinator.");

        internal IStreamNodeCoordinator CoordinatorCore => _coordinator;

        public IReadOnlyDictionary<string, IReadOnlyList<int>> AssignedPartitions =>
            _assignedPartitions.ToDictionary(
                kvp => kvp.Key,
                kvp => (IReadOnlyList<int>)kvp.Value.AsReadOnly());

        // ── Events ────────────────────────────────────────────────────────────

        public event EventHandler<NodeStatusChangedEventArgs> StatusChanged;

        // ── Constructor ───────────────────────────────────────────────────────

        public BeepStreamingNode(EventStreamingCoordinator coordinator, BeepStreamNodeConfig config = null)
            : this((IStreamNodeCoordinator)coordinator, config)
        {
        }

        /// <summary>
        /// Create a node around any coordinator implementation that satisfies the
        /// host/runtime contract.
        /// </summary>
        public BeepStreamingNode(IStreamNodeCoordinator coordinator, BeepStreamNodeConfig config = null)
        {
            _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
            Config = config ?? new BeepStreamNodeConfig();
            NodeId = Config.NodeId ?? Guid.NewGuid().ToString("N")[..12];
            Role = Config.Role;
        }

        // ── Lifecycle ─────────────────────────────────────────────────────────

        public async Task StartAsync(CancellationToken cancellationToken = default)
        {
            if (_status == NodeStatus.Running) return;
            SetStatus(NodeStatus.Starting);

            await _coordinator.StartAsync(cancellationToken).ConfigureAwait(false);
            _startedAt = DateTime.UtcNow;

            SetStatus(NodeStatus.Running);
        }

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            if (_status == NodeStatus.Stopped || _status == NodeStatus.Created) return;
            SetStatus(NodeStatus.Stopping);

            await _coordinator.StopAsync(cancellationToken).ConfigureAwait(false);

            SetStatus(NodeStatus.Stopped);
        }

        // ── Health ────────────────────────────────────────────────────────────

        public NodeHealthSnapshot GetHealth()
        {
            return new NodeHealthSnapshot
            {
                NodeId = NodeId,
                Status = _status,
                Uptime = _status == NodeStatus.Running ? DateTime.UtcNow - _startedAt : TimeSpan.Zero,
                TopicCount = _coordinator.AllTopics.Count()
            };
        }

        // ── Partition Assignment (called by cluster / controller) ─────────────

        internal void AssignPartitions(string topic, IReadOnlyList<int> partitions)
        {
            _assignedPartitions[topic] = new List<int>(partitions);
        }

        internal void RevokePartitions(string topic)
        {
            _assignedPartitions.TryRemove(topic, out _);
        }

        internal void RevokeAllPartitions()
        {
            _assignedPartitions.Clear();
        }

        // ── IAsyncDisposable ──────────────────────────────────────────────────

        public async ValueTask DisposeAsync()
        {
            if (_status == NodeStatus.Running || _status == NodeStatus.Starting)
            {
                await StopAsync().ConfigureAwait(false);
            }
            _coordinator.Dispose();
        }

        // ── Private ───────────────────────────────────────────────────────────

        private void SetStatus(NodeStatus newStatus)
        {
            var prev = _status;
            _status = newStatus;
            StatusChanged?.Invoke(this, new NodeStatusChangedEventArgs
            {
                NodeId = NodeId,
                PreviousStatus = prev,
                CurrentStatus = newStatus
            });
        }
    }
}
