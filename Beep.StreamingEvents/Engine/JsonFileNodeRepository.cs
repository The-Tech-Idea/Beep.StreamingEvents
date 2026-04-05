using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// JSON-file-backed implementation of both <see cref="INodeRepository"/> and
    /// <see cref="INodeRegistry"/>.
    /// <para>
    /// Node registrations are persisted to <c>beep-nodes.json</c> via the embedded
    /// <see cref="FileBackedNodeRegistry"/>.  Per-node configuration blobs are stored as
    /// individual <c>beep-node-{id}.json</c> files under <see cref="_configDirectory"/>.
    /// </para>
    /// <para>
    /// The sync <see cref="INodeRegistry"/> surface (used by
    /// <see cref="NodeRegistrySyncService"/>) is served from an in-memory cache maintained
    /// by <see cref="FileBackedNodeRegistry"/>; no blocking I/O occurs on the hot path.
    /// </para>
    /// </summary>
    public sealed class JsonFileNodeRepository : INodeRepository, INodeRegistry, IDisposable
    {
        private readonly FileBackedNodeRegistry _registry;
        private readonly string _configDirectory;

        // ── Construction ──────────────────────────────────────────────────────

        public JsonFileNodeRepository(IOptions<NodeRepositoryOptions> options)
        {
            var opts = options.Value;
            _registry = new FileBackedNodeRegistry(opts.RegistryFilePath);  // null = auto-resolve
            _configDirectory = Path.GetFullPath(opts.ConfigDirectory);
            Directory.CreateDirectory(_configDirectory);
        }

        // ── Probe-interval passthrough (used by NodeRegistrySyncService) ──────

        /// <summary>How often (seconds) the sync service probes each node. From the registry file.</summary>
        public int ProbeIntervalSeconds => _registry.ProbeIntervalSeconds;

        /// <summary>Per-probe HTTP timeout in seconds. From the registry file.</summary>
        public int ProbeTimeoutSeconds  => _registry.ProbeTimeoutSeconds;

        // ══════════════════════════════════════════════════════════════════════
        // INodeRegistry — sync delegation to FileBackedNodeRegistry
        // ══════════════════════════════════════════════════════════════════════

        public void Register(RemoteNodeInfo node) => _registry.Register(node);
        public bool Unregister(string nodeId)     => _registry.Unregister(nodeId);

        public void UpdateStatus(string nodeId, string status, int topicCount, TimeSpan uptime)
            => _registry.UpdateStatus(nodeId, status, topicCount, uptime);

        public RemoteNodeInfo? Get(string nodeId)           => _registry.Get(nodeId);
        public IReadOnlyList<RemoteNodeInfo> GetAll()       => _registry.GetAll();
        public IReadOnlyList<RemoteNodeInfo> GetLeaders()   => _registry.GetLeaders();
        public IReadOnlyList<RemoteNodeInfo> GetOrphans()   => _registry.GetOrphans();
        public bool Contains(string nodeId)                 => _registry.Contains(nodeId);
        public int Count                                    => _registry.Count;

        // ══════════════════════════════════════════════════════════════════════
        // INodeRepository — lifecycle
        // ══════════════════════════════════════════════════════════════════════

        /// <inheritdoc/>
        /// <remarks>
        /// The JSON-file backend initialises itself in the constructor (file load + watcher).
        /// This method is a no-op; it exists only to satisfy the interface contract.
        /// </remarks>
        public Task EnsureInitializedAsync(CancellationToken ct = default)
            => Task.CompletedTask;

        // ══════════════════════════════════════════════════════════════════════
        // INodeRepository — node registration CRUD (async wrappers over sync registry)
        // ══════════════════════════════════════════════════════════════════════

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
        {
            var removed = _registry.Unregister(nodeId);
            return Task.FromResult(removed);
        }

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

        // ══════════════════════════════════════════════════════════════════════
        // INodeRepository — per-node config  (typed model ↔ JSON file)
        // ══════════════════════════════════════════════════════════════════════

        private static readonly JsonSerializerOptions _jsonWrite = new()
        {
            WriteIndented          = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNamingPolicy   = JsonNamingPolicy.CamelCase,
        };

        private static readonly JsonSerializerOptions _jsonRead = new(JsonSerializerDefaults.Web)
        {
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
        };

        /// <inheritdoc/>
        public string? GetNodeConfigPath(string nodeId)
            => Path.Combine(_configDirectory, $"beep-node-{nodeId}.json");

        /// <inheritdoc/>
        public async Task<NodeConfigRecord?> GetNodeConfigAsync(string nodeId, CancellationToken ct = default)
        {
            var path = GetNodeConfigPath(nodeId)!;
            if (!File.Exists(path)) return null;
            var bytes = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
            var raw   = JsonSerializer.Deserialize<NodeConfigFileModel>(bytes, _jsonRead);
            return raw is null ? null : FileModelToRecord(raw);
        }

        /// <inheritdoc/>
        public async Task SaveNodeConfigAsync(string nodeId, NodeConfigRecord config, CancellationToken ct = default)
        {
            var path  = GetNodeConfigPath(nodeId)!;
            var model = RecordToFileModel(config);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(model, _jsonWrite);
            await File.WriteAllBytesAsync(path, bytes, ct).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public Task<bool> RemoveNodeConfigAsync(string nodeId, bool archive = false, CancellationToken ct = default)
        {
            var path = GetNodeConfigPath(nodeId)!;
            if (!File.Exists(path)) return Task.FromResult(false);

            if (archive)
                File.Move(path, path + ".bak", overwrite: true);
            else
                File.Delete(path);

            return Task.FromResult(true);
        }

        // ── domain model ↔ file JSON model conversion ─────────────────────────

        private static NodeConfigRecord FileModelToRecord(NodeConfigFileModel m) => new()
        {
            NodeId                  = m.NodeId,
            Role                    = m.Role,
            Port                    = m.Http?.Port ?? m.MetricsPort ?? 0,
            StorageProvider         = m.StorageProvider,
            StorageDataDir          = m.Storage?.File?.DataDir,
            StorageConnectionString = m.Storage?.Sqlite?.ConnectionString
                                   ?? m.Storage?.Postgres?.ConnectionString
                                   ?? m.Storage?.SqlServer?.ConnectionString
                                   ?? m.Storage?.LiteDb?.ConnectionString
                                   ?? m.Storage?.Redis?.ConnectionString,
            ClusterSeeds            = m.Cluster?.Seeds,
            ReplicationFactor       = m.Cluster?.ReplicationFactor ?? 1,
        };

        private static NodeConfigFileModel RecordToFileModel(NodeConfigRecord r)
        {
            NodeConfigFileModel.StorageSection? storage = null;
            var provider = r.StorageProvider?.ToLowerInvariant();
            if (provider is not null && provider != "memory")
            {
                storage = new NodeConfigFileModel.StorageSection();
                switch (provider)
                {
                    case "file":      storage.File      = new() { DataDir          = r.StorageDataDir          ?? "./beep-data" }; break;
                    case "sqlite":    storage.Sqlite    = new() { ConnectionString = r.StorageConnectionString }; break;
                    case "litedb":    storage.LiteDb    = new() { ConnectionString = r.StorageConnectionString }; break;
                    case "postgres":  storage.Postgres  = new() { ConnectionString = r.StorageConnectionString }; break;
                    case "sqlserver": storage.SqlServer = new() { ConnectionString = r.StorageConnectionString }; break;
                    case "redis":     storage.Redis     = new() { ConnectionString = r.StorageConnectionString }; break;
                }
            }

            return new NodeConfigFileModel
            {
                NodeId          = r.NodeId,
                Role            = r.Role,
                MetricsPort     = r.Port > 0 ? r.Port : null,
                StorageProvider = r.StorageProvider,
                Storage         = storage,
                Cluster         = string.IsNullOrWhiteSpace(r.ClusterSeeds) ? null
                                    : new() { Seeds = r.ClusterSeeds, ReplicationFactor = r.ReplicationFactor },
                Http            = r.Port > 0 ? new() { Port = r.Port } : null,
            };
        }

        // ── Private file-format POCO — mirrors beep-node-{id}.json on disk ────

        private sealed class NodeConfigFileModel
        {
            [JsonPropertyName("nodeId")]          public string?         NodeId          { get; set; }
            [JsonPropertyName("role")]            public string?         Role            { get; set; }
            [JsonPropertyName("metricsPort")]     public int?            MetricsPort     { get; set; }
            [JsonPropertyName("storageProvider")] public string?         StorageProvider { get; set; }
            [JsonPropertyName("storage")]         public StorageSection? Storage         { get; set; }
            [JsonPropertyName("cluster")]         public ClusterSection? Cluster         { get; set; }
            [JsonPropertyName("http")]            public HttpSection?    Http            { get; set; }

            public sealed class StorageSection
            {
                [JsonPropertyName("file")]      public FileSection?    File      { get; set; }
                [JsonPropertyName("sqlite")]    public ConnStrSection? Sqlite    { get; set; }
                [JsonPropertyName("litedb")]    public ConnStrSection? LiteDb    { get; set; }
                [JsonPropertyName("postgres")]  public ConnStrSection? Postgres  { get; set; }
                [JsonPropertyName("sqlserver")] public ConnStrSection? SqlServer { get; set; }
                [JsonPropertyName("redis")]     public ConnStrSection? Redis     { get; set; }
            }
            public sealed class FileSection    { [JsonPropertyName("dataDir")]          public string? DataDir          { get; set; } }
            public sealed class ConnStrSection { [JsonPropertyName("connectionString")] public string? ConnectionString { get; set; } }
            public sealed class ClusterSection { [JsonPropertyName("seeds")] public string? Seeds { get; set; } [JsonPropertyName("replicationFactor")] public int ReplicationFactor { get; set; } = 1; }
            public sealed class HttpSection    { [JsonPropertyName("port")]             public int     Port             { get; set; } }
        }

        // ══════════════════════════════════════════════════════════════════════
        // Dispose
        // ══════════════════════════════════════════════════════════════════════

        public void Dispose() => _registry.Dispose();
    }
}
