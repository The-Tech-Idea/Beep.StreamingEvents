using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Storage;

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
            var topicNames = _coordinator.AllTopics
                .Select(topic => topic.ResolvedTopicName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var storageProvider = ResolveStorageProvider();
            var (pendingMessages, activeConsumerGroups) = GetLagProjection();
            var storedBytes = GetStoredBytes(storageProvider);
            var (diskCapacityBytes, diskFreeBytes) = GetDiskProjection(storageProvider);

            return new NodeHealthSnapshot
            {
                NodeId = NodeId,
                Status = _status,
                Uptime = _status == NodeStatus.Running ? DateTime.UtcNow - _startedAt : TimeSpan.Zero,
                TopicCount = topicNames.Length,
                TotalMessagesIn = topicNames.Sum(topic => _coordinator.ReadCounter(topic, "published")),
                TotalMessagesOut = topicNames.Sum(topic => _coordinator.ReadCounter(topic, "consumed")),
                IngressBytes = topicNames.Sum(topic => _coordinator.ReadCounter(topic, "ingress-bytes")),
                EgressBytes = topicNames.Sum(topic => _coordinator.ReadCounter(topic, "egress-bytes")),
                PendingMessages = pendingMessages,
                StoredBytes = storedBytes,
                DiskCapacityBytes = diskCapacityBytes,
                DiskFreeBytes = diskFreeBytes,
                ActiveConsumerGroups = activeConsumerGroups,
            };
        }

        private (long PendingMessages, int ActiveConsumerGroups) GetLagProjection()
        {
            var coordinator = _coordinator as EventStreamingCoordinator;
            var lagMonitor = coordinator?.RuntimeServices.ConsumerLagMonitor;
            if (lagMonitor is null)
                return (0, 0);

            try
            {
                IReadOnlyList<ConsumerGroupLagReport> reports = lagMonitor switch
                {
                    InMemoryLagMonitor inMemory => inMemory.GetAllLags(),
                    _ => lagMonitor.GetAllLagsAsync().GetAwaiter().GetResult()
                };
                if (reports is null)
                    return (0, 0);

                var pendingMessages = 0L;
                var activeGroups = new HashSet<string>(StringComparer.Ordinal);

                foreach (var snapshot in reports.SelectMany(report => report.Snapshots ?? Array.Empty<LagSnapshot>()))
                {
                    if (!OwnsPartition(snapshot.Topic, snapshot.Partition))
                        continue;

                    pendingMessages += snapshot.Lag;
                    if (!string.IsNullOrWhiteSpace(snapshot.ConsumerGroup))
                        activeGroups.Add(snapshot.ConsumerGroup);
                }

                return (pendingMessages, activeGroups.Count);
            }
            catch
            {
                return (0, 0);
            }
        }

        private bool OwnsPartition(string topic, int partition)
        {
            if (_assignedPartitions.IsEmpty)
                return true;

            return _assignedPartitions.TryGetValue(topic, out var partitions)
                && partitions.Contains(partition);
        }

        private IStreamStorageProvider? ResolveStorageProvider()
        {
            var coordinator = _coordinator as EventStreamingCoordinator;
            if (coordinator?.Broker is not StorageBackedBrokerAdapter storageBackedBroker)
                return null;

            return storageBackedBroker.StorageProvider switch
            {
                TieredReadRouter tieredReadRouter => tieredReadRouter.HotProvider,
                _ => storageBackedBroker.StorageProvider,
            };
        }

        private long GetStoredBytes(IStreamStorageProvider? storageProvider)
        {
            if (storageProvider is not FileBasedStorageProvider fileStorageProvider)
                return 0;

            try
            {
                var storageRoot = Path.GetFullPath(fileStorageProvider.DataDirectory);
                if (!Directory.Exists(storageRoot))
                    return 0;

                var partitionDirectories = ResolveStorageDirectories(storageRoot)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (partitionDirectories.Length == 0)
                    return SumDirectory(storageRoot);

                return partitionDirectories.Sum(SumDirectory);
            }
            catch
            {
                return 0;
            }
        }

        private IEnumerable<string> ResolveStorageDirectories(string storageRoot)
        {
            if (_assignedPartitions.IsEmpty)
            {
                yield return storageRoot;
                yield break;
            }

            foreach (var assignment in _assignedPartitions)
            {
                var topicDirectory = Path.Combine(storageRoot, CrossPlatformPath.SanitizeName(assignment.Key));
                foreach (var partition in assignment.Value.Distinct())
                {
                    var partitionDirectory = Path.Combine(topicDirectory, $"partition-{partition}");
                    if (Directory.Exists(partitionDirectory))
                        yield return partitionDirectory;
                }
            }
        }

        private static long SumDirectory(string directoryPath)
        {
            long total = 0;
            foreach (var filePath in Directory.EnumerateFiles(directoryPath, "*", SearchOption.AllDirectories))
            {
                try
                {
                    total += new FileInfo(filePath).Length;
                }
                catch
                {
                }
            }

            return total;
        }

        private static (long DiskCapacityBytes, long DiskFreeBytes) GetDiskProjection(IStreamStorageProvider? storageProvider)
        {
            if (storageProvider is not FileBasedStorageProvider fileStorageProvider)
                return (0, 0);

            try
            {
                var storageRoot = Path.GetFullPath(fileStorageProvider.DataDirectory);
                var driveRoot = Path.GetPathRoot(storageRoot);
                if (string.IsNullOrWhiteSpace(driveRoot))
                    return (0, 0);

                var drive = new DriveInfo(driveRoot);
                return drive.IsReady
                    ? (drive.TotalSize, drive.AvailableFreeSpace)
                    : (0, 0);
            }
            catch
            {
                return (0, 0);
            }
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
