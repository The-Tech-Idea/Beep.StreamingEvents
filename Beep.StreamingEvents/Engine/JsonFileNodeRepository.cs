using System;
using System.IO;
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
    public sealed partial class JsonFileNodeRepository : INodeRepository, INodeRegistry, IDisposable
    {
        private readonly FileBackedNodeRegistry _registry;
        private readonly string _configDirectory;

        public JsonFileNodeRepository(IOptions<NodeRepositoryOptions> options)
        {
            var opts = options.Value;
            _registry = new FileBackedNodeRegistry(opts.RegistryFilePath);  // null = auto-resolve
            _configDirectory = Path.GetFullPath(opts.ConfigDirectory);
            Directory.CreateDirectory(_configDirectory);
        }
    }
}
