using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class FileBackedNodeRegistry
    {
        /// <summary>
        /// How often (seconds) <see cref="NodeRegistrySyncService"/> probes each node.
        /// Sourced from the loaded file; defaults to 30 s.
        /// </summary>
        public int ProbeIntervalSeconds => _fileModel.ProbeIntervalSeconds;

        /// <summary>Per-probe HTTP timeout in seconds. Defaults to 5 s.</summary>
        public int ProbeTimeoutSeconds => _fileModel.ProbeTimeoutSeconds;

        public void Register(RemoteNodeInfo node)
        {
            _inner.Register(node);
            ScheduleSave();
        }

        public bool Unregister(string nodeId)
        {
            var removed = _inner.Unregister(nodeId);
            if (removed) ScheduleSave();
            return removed;
        }

        public void UpdateStatus(string nodeId, string status, int topicCount, TimeSpan uptime)
        {
            _inner.UpdateStatus(nodeId, status, topicCount, uptime);
        }

        public RemoteNodeInfo? Get(string nodeId) => _inner.Get(nodeId);

        public IReadOnlyList<RemoteNodeInfo> GetAll() => _inner.GetAll();

        public IReadOnlyList<RemoteNodeInfo> GetLeaders() => _inner.GetLeaders();

        public IReadOnlyList<RemoteNodeInfo> GetOrphans() => _inner.GetOrphans();

        public bool Contains(string nodeId) => _inner.Contains(nodeId);

        public int Count => _inner.Count;
    }
}