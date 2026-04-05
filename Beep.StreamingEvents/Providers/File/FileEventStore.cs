using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="IEventStore"/> for durable event sourcing.
    /// Layout: <c>{dataDir}/event_store/{streamId}/</c> with one JSON file per event version.
    /// </summary>
    public sealed class FileEventStore : IEventStore
    {
        private readonly string _dir;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileEventStore(BeepStreamConfigFile config)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "event_store");
            Directory.CreateDirectory(_dir);
        }

        public FileEventStore(string dataDir)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "event_store");
            Directory.CreateDirectory(_dir);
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

            var streamDir = GetStreamDir(streamId);
            long currentVersion = GetMaxVersion(streamDir);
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

            Directory.CreateDirectory(streamDir);

            long nextVersion = currentVersion + 1;
            foreach (var record in eventList)
            {
                var doc = new EventDoc
                {
                    StreamId = streamId,
                    Version = nextVersion,
                    EventType = record.EventType ?? string.Empty,
                    PayloadBytesBase64 = record.PayloadBytes.Length > 0
                        ? Convert.ToBase64String(record.PayloadBytes.ToArray())
                        : string.Empty,
                    ContentType = record.ContentType ?? "application/json",
                    OccurredAt = record.OccurredAt,
                    CorrelationId = record.CorrelationId,
                    CausationId = record.CausationId,
                    Metadata = record.Metadata is { Count: > 0 }
                        ? new Dictionary<string, string>(record.Metadata)
                        : null
                };

                var path = Path.Combine(streamDir, $"{nextVersion:D10}.json");
                AtomicWrite(path, doc);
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

            var streamDir = GetStreamDir(streamId);
            if (!Directory.Exists(streamDir))
                throw new StreamNotFoundException(streamId);

            var files = GetEventFiles(streamDir);
            if (files.Count == 0)
                throw new StreamNotFoundException(streamId);

            var allDocs = files.Select(LoadDoc).OrderBy(d => d.Version).ToList();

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

            var streamDir = GetStreamDir(streamId);
            if (!Directory.Exists(streamDir))
                throw new StreamNotFoundException(streamId);

            var files = GetEventFiles(streamDir);
            if (files.Count == 0)
                throw new StreamNotFoundException(streamId);

            var allDocs = files.Select(LoadDoc).OrderBy(d => d.Version).ToList();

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

            var streamDir = GetStreamDir(streamId);
            if (Directory.Exists(streamDir))
                Directory.Delete(streamDir, true);

            return Task.CompletedTask;
        }

        public Task<bool> StreamExistsAsync(string streamId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(streamId)) throw new ArgumentException("Stream ID required.", nameof(streamId));

            var streamDir = GetStreamDir(streamId);
            if (!Directory.Exists(streamDir)) return Task.FromResult(false);
            return Task.FromResult(GetEventFiles(streamDir).Count > 0);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string GetStreamDir(string streamId)
            => Path.Combine(_dir, CrossPlatformPath.SanitizeName(streamId));

        private static long GetMaxVersion(string streamDir)
        {
            if (!Directory.Exists(streamDir)) return 0;
            var files = GetEventFiles(streamDir);
            if (files.Count == 0) return 0;

            long max = 0;
            foreach (var f in files)
            {
                var name = Path.GetFileNameWithoutExtension(f);
                if (long.TryParse(name, out var ver) && ver > max) max = ver;
            }
            return max;
        }

        private static List<string> GetEventFiles(string streamDir)
            => new List<string>(Directory.GetFiles(streamDir, "*.json"));

        private static EventDoc LoadDoc(string path)
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<EventDoc>(json) ?? throw new InvalidOperationException($"Failed to deserialize {path}");
        }

        private static EventStoreRecord ToRecord(EventDoc d)
        {
            return new EventStoreRecord
            {
                StreamId = d.StreamId ?? string.Empty,
                Version = d.Version,
                EventType = d.EventType ?? string.Empty,
                PayloadBytes = !string.IsNullOrEmpty(d.PayloadBytesBase64)
                    ? Convert.FromBase64String(d.PayloadBytesBase64)
                    : Array.Empty<byte>(),
                ContentType = d.ContentType ?? "application/json",
                OccurredAt = d.OccurredAt,
                CorrelationId = d.CorrelationId!,
                CausationId = d.CausationId!,
                Metadata = d.Metadata ?? new Dictionary<string, string>(StringComparer.Ordinal)
            };
        }

        private void AtomicWrite<T>(string path, T doc)
        {
            var tmp = path + ".tmp";
            var json = JsonSerializer.Serialize(doc, s_json);
            File.WriteAllText(tmp, json);
            File.Move(tmp, path, overwrite: true);
        }

        // ── Inner document ────────────────────────────────────────────────────

        private sealed class EventDoc
        {
            public string? StreamId { get; set; }
            public long Version { get; set; }
            public string? EventType { get; set; }
            public string? PayloadBytesBase64 { get; set; }
            public string? ContentType { get; set; }
            public DateTimeOffset OccurredAt { get; set; }
            public string? CorrelationId { get; set; }
            public string? CausationId { get; set; }
            public Dictionary<string, string>? Metadata { get; set; }
        }
    }
}
