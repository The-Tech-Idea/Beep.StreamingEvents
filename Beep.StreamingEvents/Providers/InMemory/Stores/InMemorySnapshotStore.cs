using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Thread-safe in-memory implementation of <see cref="ISnapshotStore{TState}"/>.
    /// Suitable for unit tests and single-process deployments.
    /// </summary>
    public sealed class InMemorySnapshotStore<TState> : ISnapshotStore<TState>
    {
        // Outer key = streamId, inner SortedList key = atVersion
        private readonly ConcurrentDictionary<string, SortedList<long, SnapshotRecord<TState>>> _store
            = new(StringComparer.Ordinal);

        /// <inheritdoc />
        public Task SaveSnapshotAsync(SnapshotRecord<TState> snapshot, CancellationToken cancellationToken = default)
        {
            if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));

            var list = _store.GetOrAdd(snapshot.StreamId, _ => new SortedList<long, SnapshotRecord<TState>>());
            lock (list)
            {
                list[snapshot.AtVersion] = snapshot;
            }
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<SnapshotRecord<TState>?> TryLoadLatestAsync(string streamId, CancellationToken cancellationToken = default)
        {
            if (!_store.TryGetValue(streamId, out var list))
                return Task.FromResult<SnapshotRecord<TState>?>(null);

            lock (list)
            {
                if (list.Count == 0)
                    return Task.FromResult<SnapshotRecord<TState>?>(null);

                return Task.FromResult<SnapshotRecord<TState>?>(list.Values[list.Count - 1]);
            }
        }

        /// <inheritdoc />
        public Task DeleteSnapshotsOlderThanAsync(string streamId, long olderThanVersion, CancellationToken cancellationToken = default)
        {
            if (!_store.TryGetValue(streamId, out var list))
                return Task.CompletedTask;

            lock (list)
            {
                var keysToRemove = list.Keys.Where(v => v < olderThanVersion).ToList();
                foreach (var key in keysToRemove)
                    list.Remove(key);
            }
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<SnapshotRecord<TState>>> ListSnapshotsAsync(string streamId, CancellationToken cancellationToken = default)
        {
            if (!_store.TryGetValue(streamId, out var list))
                return Task.FromResult<IReadOnlyList<SnapshotRecord<TState>>>(Array.Empty<SnapshotRecord<TState>>());

            lock (list)
            {
                // Return in descending version order (latest first)
                var result = list.Values.Reverse().ToList();
                return Task.FromResult<IReadOnlyList<SnapshotRecord<TState>>>(result);
            }
        }
    }
}
