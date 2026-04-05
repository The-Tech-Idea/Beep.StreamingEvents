using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Background service that periodically probes every node registered in the
    /// <see cref="INodeRepository"/> and keeps its runtime status current.
    /// <para>
    /// The probe interval and per-probe timeout are read from the repository implementation;
    /// the JSON-file backend reads them from <c>beep-nodes.json</c>, while the SQLite backend
    /// uses defaults (30 s interval, 5 s timeout).
    /// </para>
    /// </summary>
    public sealed class NodeRegistrySyncService : BackgroundService
    {
        private readonly INodeRepository             _registry;
        private readonly RemoteNodeClient           _client;
        private readonly ILogger<NodeRegistrySyncService> _logger;
        private readonly TimeSpan                   _probeInterval;
        private readonly TimeSpan                   _probeTimeout;

        public NodeRegistrySyncService(
            INodeRepository repository,
            RemoteNodeClient client,
            ILogger<NodeRegistrySyncService> logger)
        {
            _registry      = repository;            // INodeRepository implements INodeRegistry
            _client        = client;
            _logger        = logger;
            _probeInterval = TimeSpan.FromSeconds(repository.ProbeIntervalSeconds);
            _probeTimeout  = TimeSpan.FromSeconds(repository.ProbeTimeoutSeconds);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "NodeRegistrySyncService started (interval={Interval}s, timeout={Timeout}s)",
                (int)_probeInterval.TotalSeconds,
                (int)_probeTimeout.TotalSeconds);

            while (!stoppingToken.IsCancellationRequested)
            {
                await ProbeAllNodesAsync(stoppingToken).ConfigureAwait(false);

                try
                {
                    await Task.Delay(_probeInterval, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Normal shutdown — exit the loop cleanly
                    break;
                }
            }

            _logger.LogInformation("NodeRegistrySyncService stopped.");
        }

        // ── Private helpers ───────────────────────────────────────────────────

        private async Task ProbeAllNodesAsync(CancellationToken ct)
        {
            var nodes = _registry.GetAll();
            if (nodes.Count == 0) return;

            var tasks = nodes.Select(n => ProbeOneAsync(n, ct));
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }

        private async Task ProbeOneAsync(RemoteNodeInfo node, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_probeTimeout);

            try
            {
                var info = await _client.ProbeAsync(node.Url, cancellationToken: cts.Token)
                                        .ConfigureAwait(false);

                if (info is not null)
                {
                    _registry.UpdateStatus(node.NodeId, info.Status, info.TopicCount, info.Uptime);
                    _logger.LogDebug("Node {Id} ({Url}) is online — status={Status}",
                        node.NodeId, node.Url, info.Status);
                }
                else
                {
                    _registry.UpdateStatus(node.NodeId, "Unreachable", node.TopicCount, node.Uptime);
                    _logger.LogWarning("Node {Id} ({Url}) returned no response",
                        node.NodeId, node.Url);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                _registry.UpdateStatus(node.NodeId, "Offline", node.TopicCount, node.Uptime);
                _logger.LogWarning("Probe failed for node {Id} ({Url}): {Msg}",
                    node.NodeId, node.Url, ex.Message);
            }
        }
    }
}
