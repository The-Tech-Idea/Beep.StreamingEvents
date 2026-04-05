using System;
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

/// <summary>
/// Provider-native description of a hot-storage segment.
/// </summary>
public sealed class HotSegmentDescriptor
{
    /// <summary>Topic that owns the segment.</summary>
    public string Topic { get; init; } = string.Empty;

    /// <summary>Partition that owns the segment.</summary>
    public int Partition { get; init; }

    /// <summary>Provider-native segment identifier.</summary>
    public string SegmentId { get; init; } = string.Empty;

    /// <summary>First offset contained in the segment.</summary>
    public long StartOffset { get; init; }

    /// <summary>Last offset contained in the segment.</summary>
    public long EndOffset { get; init; }

    /// <summary>Stored size of the segment in bytes.</summary>
    public long SizeBytes { get; init; }

    /// <summary>Creation time associated with the segment.</summary>
    public DateTimeOffset CreatedAt { get; init; }
}