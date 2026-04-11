using System;
using System.Net.Http;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Default implementation of <see cref="INodeAdminManager"/>.
    /// <para>
    /// All persistence is delegated to the injected <see cref="INodeProjectionStore"/> and
    /// <see cref="INodeConfigStore"/>. The backend (JSON-file or SQLite) is selected at startup
    /// via DI; <c>NodeAdminManager</c> has no knowledge of file paths or SQL details.
    /// </para>
    /// </summary>
    public sealed partial class NodeAdminManager : INodeAdminManager
    {
        private readonly INodeProjectionStore _projectionStore;
        private readonly INodeConfigStore _configStore;
        private readonly HttpClient _http;
        private readonly ILogger<NodeAdminManager>? _logger;

        /// <param name="projectionStore">Node projection/read-model store.</param>
        /// <param name="configStore">Persisted node configuration store.</param>
        /// <param name="http">
        /// Shared <see cref="HttpClient"/> injected from DI, used by node discovery probes.
        /// Configure <see cref="HttpClient.Timeout"/> on the instance before registration
        /// (per-discovery timeout is applied via <c>CancellationToken</c>).
        /// The caller owns the client's lifetime.
        /// </param>
        /// <param name="logger">Optional logger.</param>
        public NodeAdminManager(
            INodeProjectionStore projectionStore,
            INodeConfigStore configStore,
            HttpClient http,
            ILogger<NodeAdminManager>? logger = null)
        {
            _projectionStore = projectionStore ?? throw new ArgumentNullException(nameof(projectionStore));
            _configStore     = configStore     ?? throw new ArgumentNullException(nameof(configStore));
            _http            = http            ?? throw new ArgumentNullException(nameof(http));
            _logger          = logger;
        }

        public NodeAdminManager(INodeRepository repository, HttpClient http, ILogger<NodeAdminManager>? logger = null)
            : this(repository, repository, http, logger)
        {
        }
    }
}

