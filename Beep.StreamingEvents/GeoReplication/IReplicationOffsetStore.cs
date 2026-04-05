using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.GeoReplication;

/// <summary>
/// Persistence seam for replication offsets.
/// Allows <see cref="GeoReplicationManager"/> to survive restarts by reloading
/// the last-committed offset for each policy/topic/partition combination.
/// </summary>
public interface IReplicationOffsetStore
{
    /// <summary>Persists the latest committed offset.</summary>
    Task SaveOffsetAsync(string policyName, string topic, int partition, long offset, CancellationToken ct = default);

    /// <summary>
    /// Returns the last persisted offset for the given key, or <c>null</c> if none exists.
    /// </summary>
    Task<long?> GetOffsetAsync(string policyName, string topic, int partition, CancellationToken ct = default);
}

/// <summary>
/// Thread-safe in-memory implementation — suitable for tests and single-process deployments.
/// </summary>
public sealed class InMemoryReplicationOffsetStore : IReplicationOffsetStore
{
    private readonly ConcurrentDictionary<string, long> _offsets = new(System.StringComparer.OrdinalIgnoreCase);

    private static string Key(string policyName, string topic, int partition)
        => $"{policyName}:{topic}:{partition}";

    public Task SaveOffsetAsync(string policyName, string topic, int partition, long offset, CancellationToken ct = default)
    {
        _offsets[Key(policyName, topic, partition)] = offset;
        return Task.CompletedTask;
    }

    public Task<long?> GetOffsetAsync(string policyName, string topic, int partition, CancellationToken ct = default)
    {
        long? result = _offsets.TryGetValue(Key(policyName, topic, partition), out var v) ? v : null;
        return Task.FromResult(result);
    }
}
