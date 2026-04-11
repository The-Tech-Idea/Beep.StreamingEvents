using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class NodeAdminManager
    {
        /// <inheritdoc/>
        public async Task<NodeDiscoveryResult> DiscoverNodesAsync(NodeDiscoveryRequest request,
            CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var candidates = BuildDiscoveryCandidates(request);
            if (candidates.Count == 0)
                return new NodeDiscoveryResult();

            if (candidates.Count > 512)
            {
                throw new InvalidOperationException(
                    $"Discovery request expanded to {candidates.Count} candidate URLs. Reduce the host range or port list.");
            }

            using var remoteClient = new RemoteNodeClient(_http);
            using var gate = new SemaphoreSlim(16);

            var discovered = new Dictionary<string, (RemoteNodeInfo Remote, string Source, bool AlreadyRegistered)>(
                StringComparer.OrdinalIgnoreCase);
            var syncRoot = new object();

            var tasks = candidates.Select(async candidate =>
            {
                await gate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    var info = await remoteClient.ProbeAsync(candidate.Url, cancellationToken: ct)
                        .ConfigureAwait(false);
                    if (info is null) return;

                    var key = BuildDiscoveryKey(info, candidate.Url);
                    var alreadyRegistered = !string.IsNullOrWhiteSpace(info.NodeId)
                        && await _projectionStore.NodeExistsAsync(info.NodeId, ct).ConfigureAwait(false);
                    lock (syncRoot)
                    {
                        if (!discovered.ContainsKey(key))
                            discovered[key] = (info, candidate.Source, alreadyRegistered);
                    }
                }
                finally
                {
                    gate.Release();
                }
            });

            await Task.WhenAll(tasks).ConfigureAwait(false);

            var addedCount = 0;
            if (request.RegisterDiscovered)
            {
                foreach (var entry in discovered.Values)
                {
                    if (!entry.AlreadyRegistered) addedCount++;
                    await _projectionStore.UpsertNodeAsync(entry.Remote, ct).ConfigureAwait(false);
                }
            }

            var nodes = discovered.Values
                .Select(entry => new DiscoveredNodeInfo
                {
                    NodeId = entry.Remote.NodeId,
                    ClusterId = entry.Remote.ClusterId,
                    MembershipState = entry.Remote.MembershipState,
                    Incarnation = entry.Remote.Incarnation,
                    Url = entry.Remote.Url,
                    Role = entry.Remote.Role,
                    Status = entry.Remote.Status,
                    LeaderUrl = entry.Remote.LeaderUrl,
                    Label = entry.Remote.Label,
                    TopicCount = entry.Remote.TopicCount,
                    Uptime = entry.Remote.Uptime,
                    Version = entry.Remote.Version,
                    AlreadyRegistered = entry.AlreadyRegistered,
                    DiscoverySource = entry.Source,
                })
                .OrderBy(node => node.NodeId, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new NodeDiscoveryResult
            {
                Nodes = nodes,
                ProbedUrls = candidates.Select(candidate => candidate.Url).ToList(),
                AddedCount = addedCount,
            };
        }

        // ── Discovery helpers (static, no I/O) ───────────────────────────

        private static List<(string Url, string Source)> BuildDiscoveryCandidates(
            NodeDiscoveryRequest request)
        {
            var ports = request.Ports
                .Where(port => port > 0 && port <= 65535)
                .Distinct()
                .ToArray();
            if (ports.Length == 0)
                ports = new[] { 9090, 9091, 9092, 9093 };

            var candidates = new List<(string Url, string Source)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void Add(string? candidate, string source)
            {
                var normalized = NormalizeDiscoveryUrl(candidate);
                if (!string.IsNullOrWhiteSpace(normalized) && seen.Add(normalized))
                    candidates.Add((normalized, source));
            }

            if (request.IncludeLocalMachine)
            {
                foreach (var host in new[] { "localhost", "127.0.0.1", Environment.MachineName })
                {
                    if (string.IsNullOrWhiteSpace(host)) continue;
                    foreach (var port in ports)
                        Add($"http://{host}:{port}", "Local");
                }
            }

            foreach (var address in request.Addresses)
            {
                foreach (var candidate in ExpandDiscoveryAddress(address, ports))
                    Add(candidate, "Explicit");
            }

            var prefix = request.NetworkPrefix?.Trim().TrimEnd('.');
            if (!string.IsNullOrWhiteSpace(prefix))
            {
                var startHost = Math.Clamp(request.StartHost, 1, 254);
                var endHost = Math.Clamp(request.EndHost, startHost, 254);
                for (var host = startHost; host <= endHost; host++)
                {
                    foreach (var port in ports)
                        Add($"http://{prefix}.{host}:{port}", "Network");
                }
            }

            return candidates;
        }

        private static IEnumerable<string> ExpandDiscoveryAddress(string? address,
            IReadOnlyCollection<int> ports)
        {
            if (string.IsNullOrWhiteSpace(address)) yield break;

            var trimmed = address.Trim().TrimEnd('/');
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            {
                yield return uri.GetLeftPart(UriPartial.Authority);
                yield break;
            }

            if (trimmed.Contains(':'))
            {
                yield return $"http://{trimmed}";
                yield break;
            }

            foreach (var port in ports)
                yield return $"http://{trimmed}:{port}";
        }

        private static string? NormalizeDiscoveryUrl(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return null;

            return new UriBuilder(uri.Scheme, uri.Host, uri.IsDefaultPort ? -1 : uri.Port)
                .Uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        }

        private static string BuildDiscoveryKey(RemoteNodeInfo info, string fallbackUrl)
            => !string.IsNullOrWhiteSpace(info.NodeId) ? info.NodeId : fallbackUrl;
    }
}