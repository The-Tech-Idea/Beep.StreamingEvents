using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Transitional composite contract for node registry, projection persistence,
    /// config persistence, and probe settings.
    /// <para>
    /// New or refactored services should prefer the narrower contracts
    /// <see cref="INodeRegistry"/>, <see cref="INodeProjectionStore"/>,
    /// <see cref="INodeConfigStore"/>, and <see cref="INodeProbeSettings"/>.
    /// Keep this composite only for compatibility while backends and constructors are being
    /// narrowed during Phase 01.
    /// </para>
    /// </summary>
    public interface INodeRepository : INodeRegistry, INodeProjectionStore, INodeConfigStore, INodeProbeSettings
    {
        /// <summary>
        /// Ensures backing storage is ready (tables created, files/dirs exist).
        /// Safe to call multiple times; no-op after first call.
        /// </summary>
        Task EnsureInitializedAsync(CancellationToken ct = default);
    }
}
