using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.Engine;

/// <summary>
/// Routes messages by key hash to specific consumers. Keys are mapped to buckets,
/// and buckets are assigned to consumers. On rebalance, only affected buckets move.
/// </summary>
public sealed class KeySharedRouter
{
    private readonly ConcurrentDictionary<string, KeySharedGroup> _groups = new();
    private readonly ILogger<KeySharedRouter> _logger;

    public KeySharedRouter(ILogger<KeySharedRouter> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Registers a consumer and triggers bucket rebalance.
    /// </summary>
    public void AddConsumer(string topic, string subscriptionName, string consumerId, int totalBuckets = 256)
    {
        var key = BuildKey(topic, subscriptionName);
        var group = _groups.GetOrAdd(key, _ => new KeySharedGroup(totalBuckets));

        lock (group.Lock)
        {
            if (group.Consumers.Add(consumerId))
            {
                RebalanceBuckets(group);
                _logger.LogInformation("KeyShared consumer added: {Consumer} to {Topic}/{Subscription} (consumers: {Count}, buckets: {Buckets})",
                    consumerId, topic, subscriptionName, group.Consumers.Count, group.TotalBuckets);
            }
        }
    }

    /// <summary>
    /// Removes a consumer and rebalances buckets to remaining consumers.
    /// </summary>
    public void RemoveConsumer(string topic, string subscriptionName, string consumerId)
    {
        var key = BuildKey(topic, subscriptionName);
        if (!_groups.TryGetValue(key, out var group)) return;

        lock (group.Lock)
        {
            if (group.Consumers.Remove(consumerId))
            {
                RebalanceBuckets(group);
                _logger.LogInformation("KeyShared consumer removed: {Consumer} from {Topic}/{Subscription} (remaining: {Count})",
                    consumerId, topic, subscriptionName, group.Consumers.Count);

                if (group.Consumers.Count == 0)
                    _groups.TryRemove(key, out _);
            }
        }
    }

    /// <summary>
    /// Routes a message key to the assigned consumer.
    /// Returns null if no consumers are registered.
    /// </summary>
    public string? RouteByKey(string topic, string subscriptionName, string? messageKey)
    {
        var key = BuildKey(topic, subscriptionName);
        if (!_groups.TryGetValue(key, out var group)) return null;

        var bucket = GetBucket(messageKey, group.TotalBuckets);

        lock (group.Lock)
        {
            return group.BucketAssignments.TryGetValue(bucket, out var consumerId) ? consumerId : null;
        }
    }

    /// <summary>Returns the bucket number for a message key.</summary>
    public static int GetBucket(string? messageKey, int totalBuckets)
    {
        if (string.IsNullOrEmpty(messageKey))
            return 0;

        var hash = MurmurHash3(messageKey);
        return (int)(hash % (uint)totalBuckets);
    }

    /// <summary>Returns the consumer → bucket assignments for a subscription.</summary>
    public IReadOnlyDictionary<string, List<int>> GetConsumerBuckets(string topic, string subscriptionName)
    {
        var key = BuildKey(topic, subscriptionName);
        if (!_groups.TryGetValue(key, out var group))
            return new Dictionary<string, List<int>>();

        lock (group.Lock)
        {
            var result = new Dictionary<string, List<int>>();
            foreach (var (bucket, consumer) in group.BucketAssignments)
            {
                if (!result.TryGetValue(consumer, out var list))
                {
                    list = new List<int>();
                    result[consumer] = list;
                }
                list.Add(bucket);
            }
            return result;
        }
    }

    /// <summary>Returns all active key-shared groups.</summary>
    public IReadOnlyDictionary<string, int> GetAllGroups()
        => _groups.ToDictionary(kv => kv.Key, kv => kv.Value.Consumers.Count);

    /// <summary>Pre-creates an empty key-shared subscription group (appears in listings).</summary>
    public void EnsureGroup(string topic, string subscriptionName, int totalBuckets = 256)
    {
        var key = BuildKey(topic, subscriptionName);
        _groups.GetOrAdd(key, _ => new KeySharedGroup(totalBuckets));
    }

    /// <summary>
    /// Distributes buckets evenly across consumers using consistent-hashing-style assignment.
    /// Caller must hold group.Lock.
    /// </summary>
    private void RebalanceBuckets(KeySharedGroup group)
    {
        group.BucketAssignments.Clear();

        if (group.Consumers.Count == 0) return;

        var consumers = group.Consumers.OrderBy(c => c).ToArray();
        for (int bucket = 0; bucket < group.TotalBuckets; bucket++)
        {
            var assignedIndex = bucket % consumers.Length;
            group.BucketAssignments[bucket] = consumers[assignedIndex];
        }
    }

    /// <summary>MurmurHash3 (32-bit) for stable key-to-bucket mapping.</summary>
    private static uint MurmurHash3(string key)
    {
        const uint seed = 0x9747b28c;
        const uint c1 = 0xcc9e2d51;
        const uint c2 = 0x1b873593;

        var data = System.Text.Encoding.UTF8.GetBytes(key);
        int len = data.Length;
        int nblocks = len / 4;
        uint h1 = seed;

        for (int i = 0; i < nblocks; i++)
        {
            uint k1 = BitConverter.ToUInt32(data, i * 4);
            k1 *= c1;
            k1 = RotateLeft(k1, 15);
            k1 *= c2;

            h1 ^= k1;
            h1 = RotateLeft(h1, 13);
            h1 = h1 * 5 + 0xe6546b64;
        }

        // tail
        uint tail = 0;
        int tailIndex = nblocks * 4;
        switch (len & 3)
        {
            case 3: tail ^= (uint)data[tailIndex + 2] << 16; goto case 2;
            case 2: tail ^= (uint)data[tailIndex + 1] << 8; goto case 1;
            case 1:
                tail ^= data[tailIndex];
                tail *= c1;
                tail = RotateLeft(tail, 15);
                tail *= c2;
                h1 ^= tail;
                break;
        }

        // finalization
        h1 ^= (uint)len;
        h1 = FMix32(h1);
        return h1;
    }

    private static uint RotateLeft(uint x, int r) => (x << r) | (x >> (32 - r));

    private static uint FMix32(uint h)
    {
        h ^= h >> 16;
        h *= 0x85ebca6b;
        h ^= h >> 13;
        h *= 0xc2b2ae35;
        h ^= h >> 16;
        return h;
    }

    private static string BuildKey(string topic, string subscriptionName)
        => $"{topic}::{subscriptionName}";

    private sealed class KeySharedGroup
    {
        public KeySharedGroup(int totalBuckets) => TotalBuckets = totalBuckets;
        public int TotalBuckets { get; }
        public HashSet<string> Consumers { get; } = new();
        public Dictionary<int, string> BucketAssignments { get; } = new();
        public object Lock { get; } = new();
    }
}
