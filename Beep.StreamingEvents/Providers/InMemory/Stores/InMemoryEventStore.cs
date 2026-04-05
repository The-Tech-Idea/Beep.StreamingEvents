using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Thread-safe, in-memory implementation of <see cref="IEventStore"/>.
    /// Suitable for unit testing, integration testing, and lightweight scenarios where
    /// durability is handled by a higher-level component (e.g. an outbox or a real event store
    /// adapter in production).
    /// <para>
    /// Concurrency model: per-stream <see cref="SemaphoreSlim"/> guards each stream's event list
    /// while allowing appends to different streams to proceed in parallel.
    /// </para>
    /// </summary>
    public sealed class InMemoryEventStore : IEventStore
    {
        // ConcurrentDictionary for O(1) stream lookup; inner List protected by per-stream lock.
        private readonly ConcurrentDictionary<string, StreamState> _streams
            = new(StringComparer.OrdinalIgnoreCase);

        // ── IEventStore ───────────────────────────────────────────────────────

        /// <inheritdoc/>
        public async Task<long> AppendAsync(
            string                        streamId,
            IEnumerable<EventStoreRecord> events,
            long                          expectedVersion   = ExpectedVersion.Any,
            CancellationToken             cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(streamId);
            ArgumentNullException.ThrowIfNull(events);

            var eventList = events as IList<EventStoreRecord> ?? events.ToList();
            if (eventList.Count == 0) throw new ArgumentException("At least one event must be supplied.", nameof(events));

            var state = _streams.GetOrAdd(streamId, _ => new StreamState());

            await state.Lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // ── Optimistic concurrency check ──────────────────────────────
                var currentVersion = state.Events.Count == 0 ? ExpectedVersion.NoStream
                                                              : (long)state.Events.Count;

                if (expectedVersion != ExpectedVersion.Any)
                {
                    // NoStream: stream must not yet exist
                    if (expectedVersion == ExpectedVersion.NoStream && currentVersion != ExpectedVersion.NoStream)
                        throw new WrongExpectedVersionException(streamId, expectedVersion, currentVersion);

                    // EmptyStream: stream may or may not exist but must have 0 events
                    if (expectedVersion == ExpectedVersion.EmptyStream && currentVersion != 0 && currentVersion != ExpectedVersion.NoStream)
                        throw new WrongExpectedVersionException(streamId, expectedVersion, currentVersion);

                    // Specific version: stream must be at exactly that version
                    if (expectedVersion >= 0 && currentVersion != expectedVersion)
                        throw new WrongExpectedVersionException(streamId, expectedVersion, currentVersion);
                }

                // ── Stamp versions and append ─────────────────────────────────
                var nextVersion = state.Events.Count == 0 ? 1L : (long)state.Events.Count + 1;
                foreach (var record in eventList)
                {
                    var stamped = new EventStoreRecord
                    {
                        StreamId      = streamId,
                        Version       = nextVersion++,
                        EventType     = record.EventType,
                        PayloadBytes  = record.PayloadBytes,
                        ContentType   = record.ContentType,
                        OccurredAt    = record.OccurredAt,
                        CorrelationId = record.CorrelationId,
                        CausationId   = record.CausationId,
                        Metadata      = record.Metadata
                    };
                    state.Events.Add(stamped);
                }

                return (long)state.Events.Count;
            }
            finally
            {
                state.Lock.Release();
            }
        }

        /// <inheritdoc/>
        public async Task<EventStoreSlice> LoadAsync(
            string            streamId,
            long              fromVersion       = 1,
            int               maxCount          = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(streamId);

            if (!_streams.TryGetValue(streamId, out var state))
                throw new StreamNotFoundException(streamId);

            await state.Lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var slice = state.Events
                    .Where(e => e.Version >= fromVersion)
                    .Take(maxCount)
                    .ToList();

                var lastVersion = slice.Count > 0 ? slice[^1].Version : (long)state.Events.Count;
                var isEnd       = slice.Count == 0 || slice[^1].Version == (long)state.Events.Count;

                return new EventStoreSlice
                {
                    Events       = slice.AsReadOnly(),
                    LastVersion  = lastVersion,
                    IsEndOfStream = isEnd
                };
            }
            finally
            {
                state.Lock.Release();
            }
        }

        /// <inheritdoc/>
        public async Task<EventStoreSlice> LoadBackwardsAsync(
            string            streamId,
            long              fromVersion       = long.MaxValue,
            int               maxCount          = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(streamId);

            if (!_streams.TryGetValue(streamId, out var state))
                throw new StreamNotFoundException(streamId);

            await state.Lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var slice = state.Events
                    .Where(e => e.Version <= fromVersion)
                    .Reverse()
                    .Take(maxCount)
                    .ToList();

                var lastVersion = slice.Count > 0 ? slice[^1].Version : 0L;

                return new EventStoreSlice
                {
                    Events        = slice.AsReadOnly(),
                    LastVersion   = lastVersion,
                    IsEndOfStream = lastVersion <= 1
                };
            }
            finally
            {
                state.Lock.Release();
            }
        }

        /// <inheritdoc/>
        public async Task DeleteStreamAsync(string streamId, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(streamId);

            if (!_streams.TryGetValue(streamId, out var state))
                return;   // idempotent — nothing to delete

            await state.Lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                _streams.TryRemove(streamId, out _);
            }
            finally
            {
                state.Lock.Release();
            }
        }

        /// <inheritdoc/>
        public Task<bool> StreamExistsAsync(string streamId, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(streamId);
            return Task.FromResult(_streams.ContainsKey(streamId));
        }

        // ── Test helpers ──────────────────────────────────────────────────────

        /// <summary>Removes all streams. Useful for test teardown.</summary>
        public void Reset() => _streams.Clear();

        /// <summary>Returns the raw event count for a stream without locking (test helper).</summary>
        public int GetEventCount(string streamId)
            => _streams.TryGetValue(streamId, out var state) ? state.Events.Count : 0;

        // ── Inner types ───────────────────────────────────────────────────────

        private sealed class StreamState
        {
            public List<EventStoreRecord> Events { get; } = new();
            public SemaphoreSlim          Lock   { get; } = new(1, 1);
        }
    }
}
