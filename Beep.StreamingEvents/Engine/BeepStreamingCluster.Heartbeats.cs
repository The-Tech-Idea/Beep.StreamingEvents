using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class BeepStreamingCluster
    {
        private readonly ConcurrentDictionary<string, CancellationTokenSource> _nodeHeartbeatCancellations = new();
        private readonly ConcurrentDictionary<string, Task> _nodeHeartbeatTasks = new();

        private async Task StartNodeHeartbeatAsync(BeepStreamingNode node)
        {
            ArgumentNullException.ThrowIfNull(node);

            await StopNodeHeartbeatAsync(node.NodeId).ConfigureAwait(false);

            var cts = new CancellationTokenSource();
            var task = RunNodeHeartbeatLoopAsync(node, cts.Token);
            _nodeHeartbeatCancellations[node.NodeId] = cts;
            _nodeHeartbeatTasks[node.NodeId] = task;
        }

        private async Task StopNodeHeartbeatAsync(string nodeId)
        {
            if (_nodeHeartbeatCancellations.TryRemove(nodeId, out var cts))
            {
                cts.Cancel();
                cts.Dispose();
            }

            if (_nodeHeartbeatTasks.TryRemove(nodeId, out var task))
            {
                try
                {
                    await task.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }
        }

        private async Task StopAllNodeHeartbeatsAsync()
        {
            foreach (var nodeId in _nodeHeartbeatTasks.Keys.ToArray())
            {
                await StopNodeHeartbeatAsync(nodeId).ConfigureAwait(false);
            }
        }

        private async Task RunNodeHeartbeatLoopAsync(BeepStreamingNode node, CancellationToken ct)
        {
            var interval = GetNodeHeartbeatInterval();

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    if (_controller != null)
                    {
                        await _controller.HeartbeatAsync(node.NodeId, node.Incarnation, ct).ConfigureAwait(false);
                    }
                    else if (_metadata != null)
                    {
                        _metadata.UpdateNodeHeartbeat(node.NodeId, node.Incarnation, DateTime.UtcNow);
                    }

                    await Task.Delay(interval, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (InvalidOperationException)
                {
                    // The controller rejected a stale incarnation; stop this runtime's heartbeat loop.
                    break;
                }
            }
        }

        private TimeSpan GetNodeHeartbeatInterval()
        {
            var configured = Config.HealthCheckInterval;
            if (configured <= TimeSpan.Zero)
                return TimeSpan.FromSeconds(1);

            var candidate = TimeSpan.FromMilliseconds(configured.TotalMilliseconds / 2);
            return candidate < TimeSpan.FromMilliseconds(100)
                ? TimeSpan.FromMilliseconds(100)
                : candidate;
        }
    }
}