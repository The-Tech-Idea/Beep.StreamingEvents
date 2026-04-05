using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IEventStore"/> for durable event sourcing.
    /// Uses a <c>_event_store</c> collection with per-stream optimistic concurrency.
    /// </summary>
    public sealed class LiteDBEventStore : IEventStore
    {
        private readonly LiteDatabase _db;
        private readonly ILiteCollection<EventDoc> _col;

        public LiteDBEventStore(BeepStreamConfigFile config)
        {
            var connStr = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                          ?? "Filename=beep_stream.db;Connection=shared";
            _db = new LiteDatabase(connStr);
            _col = _db.GetCollection<EventDoc>("_event_store");
            _col.EnsureIndex(x => x.StreamId);
            _col.EnsureIndex(x => x.CompositeKey, true);
        }

        public LiteDBEventStore(LiteDatabase db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _col = _db.GetCollection<EventDoc>("_event_store");
            _col.EnsureIndex(x => x.StreamId);
            _col.EnsureIndex(x => x.CompositeKey, true);
        }

        // ── IEventStore ───────────────────────────────────────────────────────

        public Task<long> AppendAsync(
            string streamId,
            IEnumerable<EventStoreRecord> events,
            long expectedVersion = ExpectedVersion.Any,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));
            ArgumentNullException.ThrowIfNull(events);

            var eventList = events as IList<EventStoreRecord> ?? events.ToList();
            if (eventList.Count == 0) throw new ArgumentException("At least one event must be supplied.", nameof(events));

            // Get current max version
            var existing = _col.Find(Query.EQ(nameof(EventDoc.StreamId), streamId))
                               .OrderByDescending(d => d.Version)
                               .FirstOrDefault();
            long currentVersion = existing?.Version ?? 0;
            long effectiveCurrent = currentVersion == 0 ? ExpectedVersion.NoStream : currentVersion;

            // Optimistic concurrency check
            if (expectedVersion != ExpectedVersion.Any)
            {
                if (expectedVersion == ExpectedVersion.NoStream && effectiveCurrent != ExpectedVersion.NoStream)
                    throw new WrongExpectedVersionException(streamId, expectedVersion, effectiveCurrent);

                if (expectedVersion == ExpectedVersion.EmptyStream && effectiveCurrent != 0 && effectiveCurrent != ExpectedVersion.NoStream)
                    throw new WrongExpectedVersionException(streamId, expectedVersion, effectiveCurrent);

                if (expectedVersion >= 0 && effectiveCurrent != expectedVersion)
                    throw new WrongExpectedVersionException(streamId, expectedVersion, effectiveCurrent);
            }

            // Append events
            long nextVersion = currentVersion + 1;
            foreach (var record in eventList)
            {
                var doc = new EventDoc
                {
                    Id = ObjectId.NewObjectId(),
                    CompositeKey = $"{streamId}::{nextVersion}",
                    StreamId = streamId,
                    Version = nextVersion,
                    EventType = record.EventType ?? string.Empty,
                    PayloadBytes = record.PayloadBytes.ToArray(),
                    ContentType = record.ContentType ?? "application/json",
                    OccurredAt = record.OccurredAt,
                    CorrelationId = record.CorrelationId,
                    CausationId = record.CausationId,
                    MetadataJson = record.Metadata is { Count: > 0 }
                        ? System.Text.Json.JsonSerializer.Serialize(record.Metadata)
                        : null
                };

                _col.Insert(doc);
                nextVersion++;
            }

            return Task.FromResult(nextVersion - 1);
        }

        public Task<EventStoreSlice> LoadAsync(
            string streamId,
            long fromVersion = 1,
            int maxCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));

            var allDocs = _col.Find(Query.EQ(nameof(EventDoc.StreamId), streamId))
                              .OrderBy(d => d.Version)
                              .ToList();

            if (allDocs.Count == 0)
                throw new StreamNotFoundException(streamId);

            var slice = allDocs
                .Where(d => d.Version >= fromVersion)
                .Take(maxCount)
                .Select(ToRecord)
                .ToList();

            long maxVersion = allDocs[^1].Version;
            var lastVersion = slice.Count > 0 ? slice[^1].Version : maxVersion;
            var isEnd = slice.Count == 0 || slice[^1].Version == maxVersion;

            return Task.FromResult(new EventStoreSlice
            {
                Events = slice.AsReadOnly(),
                LastVersion = lastVersion,
                IsEndOfStream = isEnd
            });
        }

        public Task<EventStoreSlice> LoadBackwardsAsync(
            string streamId,
            long fromVersion = long.MaxValue,
            int maxCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));

            var allDocs = _col.Find(Query.EQ(nameof(EventDoc.StreamId), streamId))
                              .OrderBy(d => d.Version)
                              .ToList();

            if (allDocs.Count == 0)
                throw new StreamNotFoundException(streamId);

            var slice = allDocs
                .Where(d => d.Version <= fromVersion)
                .Reverse()
                .Take(maxCount)
                .Select(ToRecord)
                .ToList();

            var lastVersion = slice.Count > 0 ? slice[^1].Version : 0L;

            return Task.FromResult(new EventStoreSlice
            {
                Events = slice.AsReadOnly(),
                LastVersion = lastVersion,
                IsEndOfStream = lastVersion <= 1
            });
        }

        public Task DeleteStreamAsync(string streamId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));
            _col.DeleteMany(Query.EQ(nameof(EventDoc.StreamId), streamId));
            return Task.CompletedTask;
        }

        public Task<bool> StreamExistsAsync(string streamId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));
            var exists = _col.Exists(Query.EQ(nameof(EventDoc.StreamId), streamId));
            return Task.FromResult(exists);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static EventStoreRecord ToRecord(EventDoc d)
        {
            Dictionary<string, string>? meta = null;
            if (!string.IsNullOrEmpty(d.MetadataJson))
                meta = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(d.MetadataJson);

            return new EventStoreRecord
            {
                StreamId = d.StreamId,
                Version = d.Version,
                EventType = d.EventType,
                PayloadBytes = d.PayloadBytes ?? Array.Empty<byte>(),
                ContentType = d.ContentType ?? "application/json",
                OccurredAt = d.OccurredAt,
                CorrelationId = d.CorrelationId!,
                CausationId = d.CausationId!,
                Metadata = meta ?? new Dictionary<string, string>(StringComparer.Ordinal)
            };
        }

        // ── Inner document ────────────────────────────────────────────────────

        private sealed class EventDoc
        {
            [BsonId]
            public ObjectId Id { get; set; } = ObjectId.NewObjectId();

            /// <summary>Unique composite key "streamId::version" for concurrency safety.</summary>
            public string CompositeKey { get; set; } = string.Empty;

            public string StreamId { get; set; } = string.Empty;
            public long Version { get; set; }
            public string EventType { get; set; } = string.Empty;
            public byte[] PayloadBytes { get; set; } = Array.Empty<byte>();
            public string ContentType { get; set; } = "application/json";
            public DateTimeOffset OccurredAt { get; set; }
            public string? CorrelationId { get; set; }
            public string? CausationId { get; set; }
            public string? MetadataJson { get; set; }
        }
    }
}
