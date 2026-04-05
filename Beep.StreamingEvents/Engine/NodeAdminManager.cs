using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Default implementation of <see cref="INodeAdminManager"/>.
    /// <para>
    /// All persistence (node registrations and per-node config) is delegated to the injected
    /// <see cref="INodeRepository"/>; the backend (JSON-file or SQLite) is selected at startup
    /// via DI — <c>NodeAdminManager</c> has no knowledge of file paths or SQL.
    /// </para>
    /// </summary>
    public sealed class NodeAdminManager : INodeAdminManager
    {
        private readonly INodeRepository _repository;
        private readonly ILogger<NodeAdminManager>? _logger;

        public NodeAdminManager(INodeRepository repository, ILogger<NodeAdminManager>? logger = null)
        {
            _repository = repository;
            _logger     = logger;
        }

        // ── INodeAdminManager: Diagnostics ────────────────────────────────────

        /// <inheritdoc/>
        public string GetConfigFilePath(string nodeId)
            => _repository.GetNodeConfigPath(nodeId) ?? $"(db:{nodeId})";

        // ── INodeAdminManager: Node lifecycle ─────────────────────────────────

        /// <inheritdoc/>
        public async Task<NodeAdminResult> RegisterNodeAsync(NodeSpec spec,
            CancellationToken ct = default)
        {
            if (spec is null) return NodeAdminResult.Fail("NodeSpec cannot be null.");
            if (string.IsNullOrWhiteSpace(spec.NodeId))
                return NodeAdminResult.Fail("NodeSpec.NodeId is required.");

            try
            {
                await _repository.SaveNodeConfigAsync(spec.NodeId, SpecToRecord(spec), ct)
                                  .ConfigureAwait(false);
                await _repository.UpsertNodeAsync(SpecToRegistryEntry(spec), ct)
                                  .ConfigureAwait(false);
                return NodeAdminResult.Ok(spec.NodeId, GetConfigFilePath(spec.NodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, spec.NodeId);
            }
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> RemoveNodeAsync(string nodeId,
            bool deleteConfigFile = false, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
                return NodeAdminResult.Fail("nodeId is required.");

            try
            {
                await _repository.RemoveNodeAsync(nodeId, ct).ConfigureAwait(false);
                await _repository.RemoveNodeConfigAsync(nodeId, archive: !deleteConfigFile, ct)
                                  .ConfigureAwait(false);
                return NodeAdminResult.Ok(nodeId);
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> UpdateNodeAsync(string nodeId, NodeSpec spec,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
                return NodeAdminResult.Fail("nodeId is required.");
            if (spec is null)
                return NodeAdminResult.Fail("NodeSpec cannot be null.", nodeId);

            spec.NodeId = nodeId;

            try
            {
                var existing = await _repository.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false);
                var merged   = MergeRecord(existing, spec);
                await _repository.SaveNodeConfigAsync(nodeId, merged, ct).ConfigureAwait(false);
                await _repository.UpsertNodeAsync(SpecToRegistryEntry(spec), ct).ConfigureAwait(false);
                return NodeAdminResult.Ok(nodeId, GetConfigFilePath(nodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> SetNodeRoleAsync(string nodeId, string role,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId)) return NodeAdminResult.Fail("nodeId is required.");
            if (string.IsNullOrWhiteSpace(role))   return NodeAdminResult.Fail("role is required.", nodeId);

            try
            {
                var record = await _repository.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false)
                             ?? new NodeConfigRecord { NodeId = nodeId };
                record.Role = role;
                await _repository.SaveNodeConfigAsync(nodeId, record, ct).ConfigureAwait(false);

                var existing = await _repository.GetNodeAsync(nodeId, ct).ConfigureAwait(false);
                if (existing != null)
                {
                    await _repository.UpsertNodeAsync(new RemoteNodeInfo
                    {
                        NodeId       = existing.NodeId,
                        Url          = existing.Url,
                        Role         = role,
                        LeaderUrl    = existing.LeaderUrl,
                        Label        = existing.Label,
                        Status       = existing.Status,
                        TopicCount   = existing.TopicCount,
                        Uptime       = existing.Uptime,
                        Version      = existing.Version,
                        LastProbed   = existing.LastProbed,
                        RegisteredAt = existing.RegisteredAt,
                    }, ct).ConfigureAwait(false);
                }

                return NodeAdminResult.Ok(nodeId, GetConfigFilePath(nodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> SetNodeStorageAsync(
            string nodeId, string provider,
            Dictionary<string, string> storageConfig,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId))   return NodeAdminResult.Fail("nodeId is required.");
            if (string.IsNullOrWhiteSpace(provider)) return NodeAdminResult.Fail("provider is required.", nodeId);

            try
            {
                var record = await _repository.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false)
                             ?? new NodeConfigRecord { NodeId = nodeId };
                record.StorageProvider = provider;
                ApplyStorageConfig(record, provider, storageConfig);
                await _repository.SaveNodeConfigAsync(nodeId, record, ct).ConfigureAwait(false);
                return NodeAdminResult.Ok(nodeId, GetConfigFilePath(nodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        // ── INodeAdminManager: Cluster management ─────────────────────────────

        /// <inheritdoc/>
        public async Task<IReadOnlyList<NodeAdminResult>> CreateClusterAsync(ClusterSpec spec,
            CancellationToken ct = default)
        {
            if (spec is null) return new[] { NodeAdminResult.Fail("ClusterSpec cannot be null.") };
            if (spec.Nodes.Count == 0)
                return new[] { NodeAdminResult.Fail("ClusterSpec.Nodes must not be empty.") };

            var seeds = spec.Nodes
                .Where(n => !string.IsNullOrWhiteSpace(n.Url))
                .Select(n => n.Url!.TrimEnd('/'))
                .ToArray();

            var results = new List<NodeAdminResult>();
            foreach (var node in spec.Nodes)
            {
                ct.ThrowIfCancellationRequested();
                node.ClusterSeeds      = seeds;
                node.ReplicationFactor = spec.ReplicationFactor;
                results.Add(await RegisterNodeAsync(node, ct).ConfigureAwait(false));
            }
            return results;
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> AssignNodeToClusterAsync(string nodeId, string[] seeds,
            int replicationFactor = 1, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId)) return NodeAdminResult.Fail("nodeId is required.");
            if (seeds is null || seeds.Length == 0)
                return NodeAdminResult.Fail("seeds must not be empty.", nodeId);

            try
            {
                var record = await _repository.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false)
                             ?? new NodeConfigRecord { NodeId = nodeId };
                record.ClusterSeeds      = string.Join(",", seeds);
                record.ReplicationFactor = replicationFactor;
                await _repository.SaveNodeConfigAsync(nodeId, record, ct).ConfigureAwait(false);
                return NodeAdminResult.Ok(nodeId, GetConfigFilePath(nodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        /// <inheritdoc/>
        public async Task<NodeAdminResult> RemoveNodeFromClusterAsync(string nodeId,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId)) return NodeAdminResult.Fail("nodeId is required.");

            try
            {
                var record = await _repository.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false);
                if (record is null) return NodeAdminResult.Ok(nodeId);

                record.ClusterSeeds      = null;
                record.ReplicationFactor = 1;
                await _repository.SaveNodeConfigAsync(nodeId, record, ct).ConfigureAwait(false);
                return NodeAdminResult.Ok(nodeId, GetConfigFilePath(nodeId));
            }
            catch (Exception ex)
            {
                return NodeAdminResult.Fail(ex.Message, nodeId);
            }
        }

        // ── INodeAdminManager: Query ──────────────────────────────────────────

        /// <inheritdoc/>
        public IReadOnlyList<RemoteNodeInfo> GetAllNodes()
            => _repository.GetAllNodesAsync().GetAwaiter().GetResult();

        /// <inheritdoc/>
        public RemoteNodeInfo? GetNode(string nodeId)
            => _repository.GetNodeAsync(nodeId).GetAwaiter().GetResult();

        /// <inheritdoc/>
        public async Task<IReadOnlyList<NodeSummaryDto>> GetNodeSummariesAsync(CancellationToken ct = default)
        {
            var registeredNodes = await _repository.GetAllNodesAsync(ct).ConfigureAwait(false);
            var summaries = await Task.WhenAll(registeredNodes.Select(node => MapRegisteredNodeAsync(node, ct)))
                .ConfigureAwait(false);

            return summaries
                .OrderBy(node => string.IsNullOrWhiteSpace(node.Label) ? node.NodeId : node.Label,
                         StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <inheritdoc/>
        public async Task<NodeDiscoveryResult> DiscoverNodesAsync(NodeDiscoveryRequest request,
            CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var candidates = BuildDiscoveryCandidates(request);
            if (candidates.Count == 0)
                return new NodeDiscoveryResult();

            if (candidates.Count > 512)
                throw new InvalidOperationException(
                    $"Discovery request expanded to {candidates.Count} candidate URLs. " +
                    "Reduce the host range or port list.");

            // Short-lived client with request-specific timeout — discovery is a bounded one-off op.
            using var httpClient  = new HttpClient
            {
                Timeout = TimeSpan.FromMilliseconds(Math.Clamp(request.TimeoutMs, 250, 10000))
            };
            using var remoteClient = new RemoteNodeClient(httpClient);
            using var gate         = new SemaphoreSlim(16);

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

                    var key               = BuildDiscoveryKey(info, candidate.Url);
                    var alreadyRegistered = !string.IsNullOrWhiteSpace(info.NodeId)
                                            && await _repository.NodeExistsAsync(info.NodeId, ct).ConfigureAwait(false);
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
                    await _repository.UpsertNodeAsync(entry.Remote, ct).ConfigureAwait(false);
                }
            }

            var nodes = discovered.Values
                .Select(entry => new DiscoveredNodeInfo
                {
                    NodeId            = entry.Remote.NodeId,
                    Url               = entry.Remote.Url,
                    Role              = entry.Remote.Role,
                    Status            = entry.Remote.Status,
                    LeaderUrl         = entry.Remote.LeaderUrl,
                    Label             = entry.Remote.Label,
                    TopicCount        = entry.Remote.TopicCount,
                    Uptime            = entry.Remote.Uptime,
                    Version           = entry.Remote.Version,
                    AlreadyRegistered = entry.AlreadyRegistered,
                    DiscoverySource   = entry.Source,
                })
                .OrderBy(n => n.NodeId, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new NodeDiscoveryResult
            {
                Nodes      = nodes,
                ProbedUrls = candidates.Select(c => c.Url).ToList(),
                AddedCount = addedCount,
            };
        }

        // ── INodeAdminManager: Config I/O ─────────────────────────────────────

        /// <inheritdoc/>
        public async Task<BeepStreamConfigFile?> LoadNodeConfigAsync(string nodeId,
            CancellationToken ct = default)
        {
            var record = await _repository.GetNodeConfigAsync(nodeId, ct).ConfigureAwait(false);
            return record is null ? null : RecordToConfigFile(record);
        }

        private async Task<NodeSummaryDto> MapRegisteredNodeAsync(RemoteNodeInfo node, CancellationToken ct)
        {
            BeepStreamConfigFile? config = null;

            try
            {
                config = await LoadNodeConfigAsync(node.NodeId, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Failed to load persisted config for node {NodeId}; returning registry data only",
                    node.NodeId);
            }

            return MapRegisteredNode(node, config);
        }

        // ── Private helpers ───────────────────────────────────────────────────

        private static NodeSummaryDto MapRegisteredNode(RemoteNodeInfo node, BeepStreamConfigFile? config)
        {
            var host = node.Url;
            var port = 0;
            var url = node.Url ?? string.Empty;
            var storageProvider = config?.GetString("storage.provider", "memory") ?? "memory";
            var clusterSeeds = config?.GetStringList("cluster.seeds") ?? Array.Empty<string>();
            var replicationFactor = config?.GetInt("cluster.replication.factor", 1) ?? 1;

            if (Uri.TryCreate(node.Url, UriKind.Absolute, out var uri))
            {
                host = uri.Host;
                port = uri.Port;
                url = uri.GetLeftPart(UriPartial.Authority);
            }

            return new NodeSummaryDto
            {
                NodeId                 = node.NodeId,
                Role                   = string.IsNullOrWhiteSpace(node.Role) ? "Unknown" : node.Role,
                Status                 = string.IsNullOrWhiteSpace(node.Status) ? "Unknown" : node.Status,
                Host                   = host ?? string.Empty,
                Port                   = port,
                Url                    = url,
                Label                  = node.Label,
                LeaderUrl              = node.LeaderUrl,
                StorageProvider        = storageProvider,
                ClusterSeedCount       = clusterSeeds.Length,
                ReplicationFactor      = replicationFactor,
                Uptime                 = node.Uptime == TimeSpan.Zero ? null : node.Uptime,
                AssignedPartitionCount = 0,
                CpuPercent             = null,
                MemoryPercent          = null,
            };
        }

        private static NodeConfigRecord SpecToRecord(NodeSpec spec) => new()
        {
            NodeId                  = spec.NodeId,
            Role                    = spec.Role,
            Port                    = spec.Port,
            StorageProvider         = spec.StorageProvider,
            StorageDataDir          = spec.StorageConfig?.GetValueOrDefault("dataDir"),
            StorageConnectionString = spec.StorageConfig?.GetValueOrDefault("connectionString"),
            ClusterSeeds            = spec.ClusterSeeds is { Length: > 0 }
                                          ? string.Join(",", spec.ClusterSeeds)
                                          : null,
            ReplicationFactor       = spec.ReplicationFactor > 0 ? spec.ReplicationFactor : 1,
        };

        private static NodeConfigRecord MergeRecord(NodeConfigRecord? existing, NodeSpec spec)
        {
            if (existing is null) return SpecToRecord(spec);

            existing.NodeId = spec.NodeId;
            if (!string.IsNullOrWhiteSpace(spec.Role)) existing.Role = spec.Role;
            if (spec.Port > 0)                         existing.Port = spec.Port;
            if (!string.IsNullOrWhiteSpace(spec.StorageProvider))
            {
                existing.StorageProvider         = spec.StorageProvider;
                existing.StorageDataDir          = spec.StorageConfig?.GetValueOrDefault("dataDir");
                existing.StorageConnectionString = spec.StorageConfig?.GetValueOrDefault("connectionString");
            }
            if (spec.ClusterSeeds is { Length: > 0 })
            {
                existing.ClusterSeeds = string.Join(",", spec.ClusterSeeds);
                if (spec.ReplicationFactor > 0)
                    existing.ReplicationFactor = spec.ReplicationFactor;
            }
            return existing;
        }

        private static void ApplyStorageConfig(NodeConfigRecord record, string provider,
            Dictionary<string, string>? config)
        {
            if (provider.Equals("file", StringComparison.OrdinalIgnoreCase))
            {
                record.StorageDataDir          = config?.GetValueOrDefault("dataDir") ?? "./beep-data";
                record.StorageConnectionString = null;
            }
            else
            {
                record.StorageDataDir          = null;
                record.StorageConnectionString = config?.GetValueOrDefault("connectionString");
            }
        }

        private static RemoteNodeInfo SpecToRegistryEntry(NodeSpec spec) => new()
        {
            NodeId    = spec.NodeId,
            Url       = spec.Url ?? string.Empty,
            Role      = spec.Role,
            LeaderUrl = spec.LeaderUrl,
            Label     = spec.Label ?? spec.NodeId,
            Status    = "configured",
        };

        private static BeepStreamConfigFile RecordToConfigFile(NodeConfigRecord r)
        {
            var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            void Set(string key, string? val) { if (!string.IsNullOrWhiteSpace(val)) props[key] = val; }

            Set("node.id",   r.NodeId);
            Set("node.role", r.Role);
            if (r.Port > 0) Set("node.metrics.port", r.Port.ToString());
            Set("storage.provider", r.StorageProvider);

            switch (r.StorageProvider?.ToLowerInvariant())
            {
                case "file":      Set("storage.file.data.dir",               r.StorageDataDir); break;
                case "sqlite":    Set("storage.sqlite.connection.string",    r.StorageConnectionString); break;
                case "litedb":    Set("storage.litedb.connection.string",    r.StorageConnectionString); break;
                case "postgres":  Set("storage.postgres.connection.string",  r.StorageConnectionString); break;
                case "sqlserver": Set("storage.sqlserver.connection.string", r.StorageConnectionString); break;
                case "redis":     Set("storage.redis.connection.string",     r.StorageConnectionString); break;
            }

            if (!string.IsNullOrWhiteSpace(r.ClusterSeeds))
            {
                Set("cluster.seeds",              r.ClusterSeeds);
                Set("cluster.replication.factor", r.ReplicationFactor.ToString());
            }

            return new BeepStreamConfigFile(props);
        }

        // ── Discovery helpers (static, no I/O) ───────────────────────────────

        private static List<(string Url, string Source)> BuildDiscoveryCandidates(
            NodeDiscoveryRequest request)
        {
            var ports = request.Ports
                .Where(p => p > 0 && p <= 65535)
                .Distinct()
                .ToArray();
            if (ports.Length == 0)
                ports = new[] { 9090, 9091, 9092, 9093 };

            var candidates = new List<(string Url, string Source)>();
            var seen       = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void Add(string? candidate, string source)
            {
                var norm = NormalizeDiscoveryUrl(candidate);
                if (!string.IsNullOrWhiteSpace(norm) && seen.Add(norm))
                    candidates.Add((norm, source));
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
                foreach (var candidate in ExpandDiscoveryAddress(address, ports))
                    Add(candidate, "Explicit");

            var prefix = request.NetworkPrefix?.Trim().TrimEnd('.');
            if (!string.IsNullOrWhiteSpace(prefix))
            {
                var startHost = Math.Clamp(request.StartHost, 1,        254);
                var endHost   = Math.Clamp(request.EndHost,   startHost, 254);
                for (var host = startHost; host <= endHost; host++)
                    foreach (var port in ports)
                        Add($"http://{prefix}.{host}:{port}", "Network");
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

