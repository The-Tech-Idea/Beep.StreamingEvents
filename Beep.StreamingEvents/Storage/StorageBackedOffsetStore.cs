using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Storage;

/// <summary>
/// Durable <see cref="IConsumerOffsetStore"/> backed by <see cref="IStreamStorageProvider"/>.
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
