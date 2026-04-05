using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// In-memory implementation of <see cref="IOffsetSeeker"/>.
    /// Tracks per-topic/partition offsets within the current process.
    /// Suitable for unit tests and single-process scenarios where broker-level offset management is not needed.
    /// </summary>
    public sealed class InMemoryOffsetSeeker : IOffsetSeeker
    {
        // Key: "topic:partition", Value: current offset
        private readonly ConcurrentDictionary<string, long> _offsets = new(StringComparer.Ordinal);

        // Track min/max offsets per partition for SeekToBeginning/SeekToEnd
        private readonly ConcurrentDictionary<string, (long Min, long Max)> _partitionBounds = new(StringComparer.Ordinal);

        /// <summary>
        /// Registers known partition bounds (test setup helper).
        /// Call this before SeekToBeginning/SeekToEnd to define the offset range.
        /// </summary>
        public void SetPartitionBounds(string topic, int partition, long minOffset, long maxOffset)
        {
            _partitionBounds[Key(topic, partition)] = (minOffset, maxOffset);
        }

        /// <inheritdoc />
        public Task SeekAsync(SeekRequest request, CancellationToken cancellationToken = default)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));

            foreach (var partition in request.Partitions)
            {
                var key = Key(request.Topic, partition);

                long targetOffset = request.Target switch
                {
                    OffsetResetTarget.Earliest => GetMinOffset(key),
                    OffsetResetTarget.Latest => GetMaxOffset(key),
                    OffsetResetTarget.SpecificOffset => request.SpecificOffset ?? 0,
                    OffsetResetTarget.Timestamp => 0, // timestamp-based seek delegated to SeekToTimestampAsync
                    _ => 0
                };

                _offsets[key] = targetOffset;
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<SeekResult>> SeekToTimestampAsync(
            SeekToTimestampRequest request, CancellationToken cancellationToken = default)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));

            // In-memory: timestamp seeking is approximated — seek to beginning as a fallback
            var results = new List<SeekResult>();
            foreach (var partition in request.Partitions)
            {
                var key = Key(request.Topic, partition);
                var previous = _offsets.TryGetValue(key, out var prev) ? prev : 0;
                var target = GetMinOffset(key);
                _offsets[key] = target;

                results.Add(new SeekResult(request.Topic, partition, target, previous, true, null));
            }

            return Task.FromResult<IReadOnlyList<SeekResult>>(results);
        }

        /// <inheritdoc />
        public Task SeekToBeginningAsync(string topic, IReadOnlyList<int> partitions, CancellationToken cancellationToken = default)
        {
            foreach (var partition in partitions)
            {
                var key = Key(topic, partition);
                _offsets[key] = GetMinOffset(key);
            }
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<SeekResult>> SeekToEndAsync(
            string topic, IReadOnlyList<int> partitions, CancellationToken cancellationToken = default)
        {
            var results = new List<SeekResult>();
            foreach (var partition in partitions)
            {
                var key = Key(topic, partition);
                var previous = _offsets.TryGetValue(key, out var prev) ? prev : 0;
                var target = GetMaxOffset(key);
                _offsets[key] = target;

                results.Add(new SeekResult(topic, partition, target, previous, true, null));
            }

            return Task.FromResult<IReadOnlyList<SeekResult>>(results);
        }

        /// <summary>Gets the current offset for a topic-partition (test helper).</summary>
        public long GetOffset(string topic, int partition)
        {
            return _offsets.TryGetValue(Key(topic, partition), out var offset) ? offset : 0;
        }

        /// <summary>Removes all offsets and bounds (test helper).</summary>
        public void Clear()
        {
            _offsets.Clear();
            _partitionBounds.Clear();
        }

        private static string Key(string topic, int partition) => $"{topic}:{partition}";

        private long GetMinOffset(string key) =>
            _partitionBounds.TryGetValue(key, out var bounds) ? bounds.Min : 0;

        private long GetMaxOffset(string key) =>
            _partitionBounds.TryGetValue(key, out var bounds) ? bounds.Max : 0;
    }
}
