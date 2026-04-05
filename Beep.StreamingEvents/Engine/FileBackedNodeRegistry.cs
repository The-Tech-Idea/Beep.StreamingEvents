using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-backed implementation of <see cref="INodeRegistry"/>.
    /// <para>
    /// Composes <see cref="InMemoryNodeRegistry"/> for all dictionary operations and adds
    /// file persistence on structural writes (Register / Unregister).
    /// </para>
    /// <para>
    /// On startup it loads known nodes from <see cref="NodeRegistryPaths"/> (same cascade as
    /// <c>beep-node.json</c>).  Whenever a node is <see cref="Register"/>ed or
    /// <see cref="Unregister"/>ed the file is saved asynchronously with a short debounce so that
    /// rapid bulk operations produce only one write.
    /// </para>
    /// <para>
    /// The file is also watched with <see cref="FileSystemWatcher"/> so that an operator can
    /// add/remove nodes in the JSON file while the process is running.  The hot-reload merges the
    /// file entries with the current in-memory state without overwriting runtime status fields
    /// (status, topicCount, uptime, lastProbed) that come from live probing.
    /// </para>
    /// </summary>
    public sealed class FileBackedNodeRegistry : INodeRegistry, IDisposable
    {
        private static readonly JsonSerializerOptions _readOpts = new(JsonSerializerDefaults.Web)
        {
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        private static readonly JsonSerializerOptions _writeOpts = new()
        {
            WriteIndented               = true,
            DefaultIgnoreCondition      = JsonIgnoreCondition.WhenWritingNull,
            PropertyNamingPolicy        = JsonNamingPolicy.CamelCase,
        };

        private readonly InMemoryNodeRegistry _inner = new();

        private readonly string _filePath;
        private readonly NodeRegistryFile _fileModel;      // holds description + probeInterval
        private FileSystemWatcher? _watcher;

        // Debounced save
        private CancellationTokenSource? _saveCts;
        private readonly SemaphoreSlim _saveLock = new(1, 1);

        private bool _disposed;

        // ── Construction ──────────────────────────────────────────────────────

        /// <param name="filePath">
        /// Explicit path to <c>beep-nodes.json</c>.  Pass <see langword="null"/> to use the
        /// auto-resolved path from <see cref="NodeRegistryPaths.Resolve()"/>.
        /// </param>
        public FileBackedNodeRegistry(string? filePath = null)
        {
            _filePath  = filePath ?? NodeRegistryPaths.Resolve();
            _fileModel = Load(_filePath);
            MergeFileModel(_fileModel);
            StartWatcher();
        }

        /// <summary>
        /// How often (seconds) <see cref="NodeRegistrySyncService"/> probes each node.
        /// Sourced from the loaded file; defaults to 30 s.
        /// </summary>
        public int ProbeIntervalSeconds => _fileModel.ProbeIntervalSeconds;

        /// <summary>Per-probe HTTP timeout in seconds.  Defaults to 5 s.</summary>
        public int ProbeTimeoutSeconds  => _fileModel.ProbeTimeoutSeconds;

        // ── INodeRegistry: Write (delegate + persist) ─────────────────────────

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
            // Status updates are NOT saved — they are ephemeral runtime state.
        }

        // ── INodeRegistry: Read (pure delegation) ─────────────────────────────

        public RemoteNodeInfo? Get(string nodeId) => _inner.Get(nodeId);
        public IReadOnlyList<RemoteNodeInfo> GetAll() => _inner.GetAll();
        public IReadOnlyList<RemoteNodeInfo> GetLeaders() => _inner.GetLeaders();
        public IReadOnlyList<RemoteNodeInfo> GetOrphans() => _inner.GetOrphans();
        public bool Contains(string nodeId) => _inner.Contains(nodeId);
        public int Count => _inner.Count;

        // ── File I/O ──────────────────────────────────────────────────────────

        /// <summary>
        /// Force an immediate save (bypasses debounce). Useful just before process exit.
        /// </summary>
        public void SaveNow() => SaveSync();

        private void ScheduleSave()
        {
            // Cancel any queued save and start a fresh 500 ms debounce window.
            _saveCts?.Cancel();
            _saveCts = new CancellationTokenSource();
            var ct = _saveCts.Token;
            Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(500, ct).ConfigureAwait(false);
                    await _saveLock.WaitAsync(ct).ConfigureAwait(false);
                    try   { SaveSync(); }
                    finally { _saveLock.Release(); }
                }
                catch (OperationCanceledException) { /* superseded */ }
            }, CancellationToken.None);
        }

        private void SaveSync()
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            // Build a file model from current in-memory entries
            var model = new NodeRegistryFile
            {
                Description          = _fileModel.Description ?? "Beep streaming node registry — auto-managed",
                ProbeIntervalSeconds = _fileModel.ProbeIntervalSeconds,
                ProbeTimeoutSeconds  = _fileModel.ProbeTimeoutSeconds,
                Nodes                = _inner.GetAll().Select(n => new NodeRegistryEntry
                {
                    NodeId    = n.NodeId,
                    Url       = n.Url,
                    Role      = n.Role,
                    Label     = string.IsNullOrWhiteSpace(n.Label) ? null : n.Label,
                    LeaderUrl = string.IsNullOrWhiteSpace(n.LeaderUrl) ? null : n.LeaderUrl,
                }).ToList(),
            };

            var tmp = _filePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(model, _writeOpts));
            File.Move(tmp, _filePath, overwrite: true);
        }

        // ── File watch (hot reload) ───────────────────────────────────────────

        private void StartWatcher()
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

            _watcher = new FileSystemWatcher(dir, Path.GetFileName(_filePath))
            {
                NotifyFilter            = NotifyFilters.LastWrite | NotifyFilters.Size,
                EnableRaisingEvents     = true,
            };
            _watcher.Changed += OnFileChanged;
        }

        private void OnFileChanged(object sender, FileSystemEventArgs e)
        {
            // Small delay so the writing process finishes flushing
            Task.Run(async () =>
            {
                await Task.Delay(300).ConfigureAwait(false);
                try
                {
                    var model = Load(_filePath);
                    MergeFileModel(model);
                    // Update interval settings
                    _fileModel.ProbeIntervalSeconds = model.ProbeIntervalSeconds;
                    _fileModel.ProbeTimeoutSeconds  = model.ProbeTimeoutSeconds;
                }
                catch { /* invalid JSON mid-write — ignore */ }
            });
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static NodeRegistryFile Load(string path)
        {
            if (!File.Exists(path)) return new NodeRegistryFile();
            try
            {
                var json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<NodeRegistryFile>(json, _readOpts)
                       ?? new NodeRegistryFile();
            }
            catch
            {
                return new NodeRegistryFile();
            }
        }

        /// <summary>
        /// Merges file entries into the in-memory dictionary.
        /// Entries already in memory (with live status) are preserved;
        /// new file entries are added; entries removed from the file are left in memory
        /// (they were registered programmatically at runtime).
        /// </summary>
        private void MergeFileModel(NodeRegistryFile model)
        {
            foreach (var entry in model.Nodes)
            {
                if (string.IsNullOrWhiteSpace(entry.NodeId) || string.IsNullOrWhiteSpace(entry.Url))
                    continue;

                // Only add if not already present — don't clobber live status
                if (!_inner.Contains(entry.NodeId))
                {
                    _inner.Register(new RemoteNodeInfo
                    {
                        NodeId       = entry.NodeId,
                        Url          = entry.Url,
                        Role         = entry.Role,
                        Label        = entry.Label ?? entry.NodeId,
                        LeaderUrl    = entry.LeaderUrl,
                        Status       = "Unknown",
                        RegisteredAt = DateTime.UtcNow,
                    });
                }
            }
        }

        // ── Dispose ───────────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _watcher?.Dispose();
            _saveCts?.Cancel();
            _saveCts?.Dispose();
            _saveLock.Dispose();
        }
    }
}
