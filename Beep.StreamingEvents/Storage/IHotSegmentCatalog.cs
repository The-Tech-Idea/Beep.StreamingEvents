using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// Optional capability for storage providers that can enumerate real hot-storage segments.
/// Tier migration uses this to avoid relying solely on per-message synthetic segment registration.
/// </summary>
public interface IHotSegmentCatalog
{
    /// <summary>
    /// Lists currently available hot-storage segments for a topic partition.
    /// Providers should return only concrete segment boundaries they can migrate safely.
    /// </summary>
    Task<IReadOnlyList<HotSegmentDescriptor>> ListSegmentsAsync(string topic, int partition, CancellationToken cancellationToken = default);
}
