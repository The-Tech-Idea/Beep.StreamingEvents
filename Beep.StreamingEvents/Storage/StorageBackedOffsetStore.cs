using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Storage;

/// <summary>
/// Bridges cluster-level offset persistence to the underlying <see cref="IStreamStorageProvider"/>.
/// <para>
/// Implements <see cref="IConsumerOffsetStore"/> by delegating to
/// <see cref="IStreamStorageProvider.CommitOffsetAsync"/> and
/// <see cref="IStreamStorageProvider.GetCommittedOffsetAsync"/>.
/// This is the canonical storage-backed implementation for cluster group protocol offsets.
/// </para>
/// <para>
/// This class does <b>not</b> implement <c>ICheckpointStore</c> — the two interfaces operate at
/// different abstraction layers with incompatible partition key schemas.
/// See <c>Docs/ConsumerPositionContracts.md</c>.
/// </para>
/// </summary>
public sealed class StorageBackedOffsetStore : IConsumerOffsetStore
{
    private readonly IStreamStorageProvider _storage;

    public StorageBackedOffsetStore(IStreamStorageProvider storage)
    {
        _storage = storage ?? throw new System.ArgumentNullException(nameof(storage));
    }

    public Task CommitOffsetAsync(string groupId, string topic, int partition, long offset, CancellationToken ct = default)
        => _storage.CommitOffsetAsync(groupId, topic, partition, offset, ct);

    public Task<long> FetchCommittedOffsetAsync(string groupId, string topic, int partition, CancellationToken ct = default)
        => _storage.GetCommittedOffsetAsync(groupId, topic, partition, ct);

    public async Task<IReadOnlyList<(string Topic, int Partition, long Offset)>> ListGroupOffsetsAsync(string groupId, CancellationToken ct = default)
    {
        var list = await _storage.ListConsumerGroupOffsetsAsync(groupId, ct).ConfigureAwait(false);
        return list.Select(o => (o.Topic, o.Partition, o.CommittedOffset)).ToList();
    }
}
