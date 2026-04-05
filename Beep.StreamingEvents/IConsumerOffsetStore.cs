using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// Unified contract for consumer offset persistence.
/// Implementations may be in-memory (fast) or storage-backed (durable).
/// </summary>
public interface IConsumerOffsetStore
{
    Task CommitOffsetAsync(string groupId, string topic, int partition, long offset, CancellationToken ct = default);
    Task<long> FetchCommittedOffsetAsync(string groupId, string topic, int partition, CancellationToken ct = default);
    Task<IReadOnlyList<(string Topic, int Partition, long Offset)>> ListGroupOffsetsAsync(string groupId, CancellationToken ct = default);
}
