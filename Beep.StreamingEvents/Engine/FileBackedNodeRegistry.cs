using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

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
    public sealed partial class FileBackedNodeRegistry : INodeRegistry, IDisposable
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
    }
}
