using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// Persists committed consumer group offsets at the <b>broker cluster group protocol</b> level.
/// <para>
/// Partitions are identified by integer partition index and long offset value —
/// the same semantics as Kafka-compatible offset commit/fetch protocol.
/// Used by <c>ConsumerGroupCoordinator</c> for group membership rebalance tracking
/// and by <c>StorageBackedBrokerAdapter</c> for durable offset persistence.
/// </para>
/// <para>
/// <b>Do not confuse with <c>ICheckpointStore</c>.</b>
/// <c>ICheckpointStore</c> tracks application-level stream-processing positions
/// with <c>string</c> partition keys and <see cref="System.DateTimeOffset"/> timestamps.
/// The two interfaces model the same underlying concept at different abstraction layers
/// with incompatible schemas — they must never be merged or treated as equivalent.
/// See <c>Docs/ConsumerPositionContracts.md</c> for the full layering diagram.
/// </para>
/// </summary>
/// <seealso cref="Storage.StorageBackedOffsetStore"/>
public interface IConsumerOffsetStore
{
    Task CommitOffsetAsync(string groupId, string topic, int partition, long offset, CancellationToken ct = default);
    Task<long> FetchCommittedOffsetAsync(string groupId, string topic, int partition, CancellationToken ct = default);
    Task<IReadOnlyList<(string Topic, int Partition, long Offset)>> ListGroupOffsetsAsync(string groupId, CancellationToken ct = default);
}
