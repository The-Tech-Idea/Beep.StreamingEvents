using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>In-memory <see cref="ICheckpointStore"/> for development and unit tests.</summary>
    public sealed class InMemoryCheckpointStore : ICheckpointStore
    {
        private readonly Dictionary<string, CheckpointRecord> _store = new(StringComparer.Ordinal);
        private readonly object _lock = new();

        public Task CommitAsync(CheckpointRecord checkpoint, CancellationToken cancellationToken = default)
        {
            var key = BuildKey(checkpoint.Topic, checkpoint.PartitionKey, checkpoint.ConsumerGroup);
            lock (_lock) _store[key] = checkpoint;
            return Task.CompletedTask;
        }

        public Task<CheckpointRecord?> GetAsync(string topic, string partitionKey, string consumerGroup, CancellationToken cancellationToken = default)
        {
            var key = BuildKey(topic, partitionKey, consumerGroup);
            lock (_lock)
            {
                _store.TryGetValue(key, out var record);
                return Task.FromResult(record);
            }
        }

        public Task PruneAsync(DateTime olderThan, CancellationToken cancellationToken = default)
        {
            lock (_lock)
            {
                var expired = new List<string>();
                foreach (var kv in _store)
                    if (kv.Value.CommittedAt.UtcDateTime < olderThan)
                        expired.Add(kv.Key);
                foreach (var k in expired) _store.Remove(k);
            }
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<CheckpointRecord>> ListAsync(string consumerGroup, CancellationToken cancellationToken = default)
        {
            List<CheckpointRecord> result;
            lock (_lock)
            {
                result = new List<CheckpointRecord>();
                foreach (var r in _store.Values)
                    if (string.Equals(r.ConsumerGroup, consumerGroup, StringComparison.Ordinal))
                        result.Add(r);
            }
            return Task.FromResult<IReadOnlyList<CheckpointRecord>>(result);
        }

        private static string BuildKey(string topic, string partition, string group) =>
            $"{topic}::{partition}::{group}";
    }
}
