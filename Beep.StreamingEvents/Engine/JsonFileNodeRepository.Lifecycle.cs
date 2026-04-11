using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class JsonFileNodeRepository
    {
        /// <inheritdoc/>
        /// <remarks>
        /// The JSON-file backend initialises itself in the constructor (file load + watcher).
        /// This method is a no-op; it exists only to satisfy the interface contract.
        /// </remarks>
        public Task EnsureInitializedAsync(CancellationToken ct = default)
            => Task.CompletedTask;

        public void Dispose() => _registry.Dispose();
    }
}