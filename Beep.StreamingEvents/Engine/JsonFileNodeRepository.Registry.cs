using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class JsonFileNodeRepository
    {
        /// <summary>How often (seconds) the sync service probes each node. From the registry file.</summary>
        public int ProbeIntervalSeconds => _registry.ProbeIntervalSeconds;

        /// <summary>Per-probe HTTP timeout in seconds. From the registry file.</summary>
        public int ProbeTimeoutSeconds => _registry.ProbeTimeoutSeconds;

        /// <inheritdoc/>
        public void Register(RemoteNodeInfo node) => _registry.Register(node);

        /// <inheritdoc/>
        public bool Unregister(string nodeId) => _registry.Unregister(nodeId);

        /// <inheritdoc/>
        public void UpdateStatus(string nodeId, string status, int topicCount, TimeSpan uptime)
            => _registry.UpdateStatus(nodeId, status, topicCount, uptime);

        /// <inheritdoc/>
        public RemoteNodeInfo? Get(string nodeId) => _registry.Get(nodeId);

        /// <inheritdoc/>
        public IReadOnlyList<RemoteNodeInfo> GetAll() => _registry.GetAll();

        /// <inheritdoc/>
        public IReadOnlyList<RemoteNodeInfo> GetLeaders() => _registry.GetLeaders();

        /// <inheritdoc/>
        public IReadOnlyList<RemoteNodeInfo> GetOrphans() => _registry.GetOrphans();

        /// <inheritdoc/>
        public bool Contains(string nodeId) => _registry.Contains(nodeId);

        /// <inheritdoc/>
        public int Count => _registry.Count;

        /// <inheritdoc/>
        public Task<IReadOnlyList<RemoteNodeInfo>> GetAllNodesAsync(CancellationToken ct = default)
            => Task.FromResult(_registry.GetAll());

        /// <inheritdoc/>
        public Task<RemoteNodeInfo?> GetNodeAsync(string nodeId, CancellationToken ct = default)
            => Task.FromResult(_registry.Get(nodeId));

        /// <inheritdoc/>
        public Task UpsertNodeAsync(RemoteNodeInfo node, CancellationToken ct = default)
        {
            _registry.Register(node);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task<bool> RemoveNodeAsync(string nodeId, CancellationToken ct = default)
            => Task.FromResult(_registry.Unregister(nodeId));

        /// <inheritdoc/>
        public Task UpdateNodeStatusAsync(string nodeId, string status, int topicCount,
            TimeSpan uptime, CancellationToken ct = default)
        {
            _registry.UpdateStatus(nodeId, status, topicCount, uptime);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task<bool> NodeExistsAsync(string nodeId, CancellationToken ct = default)
            => Task.FromResult(_registry.Contains(nodeId));
    }
}