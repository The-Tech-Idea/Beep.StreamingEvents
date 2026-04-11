using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-backed <see cref="ISnapshotStore{TState}"/>.
    /// Layout: <c>{dataDir}/snapshots/{sanitizedStreamId}/{snapshotId}.json</c>.
    /// TState is serialized as JSON.
    /// </summary>
    public sealed class FileSnapshotStore<TState> : ISnapshotStore<TState>
    {
        private sealed class SnapDoc
        {
            public string SnapshotId { get; set; } = "";
            public string StreamId { get; set; } = "";
            public long AtVersion { get; set; }
            public string StateJson { get; set; } = "";
            public string CreatedAt { get; set; } = "";
        }

        private readonly string _snapshotsDir;
        private readonly ILogger<FileSnapshotStore<TState>>? _logger;

        public FileSnapshotStore(BeepStreamConfigFile config, ILogger<FileSnapshotStore<TState>>? logger = null)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _snapshotsDir = Path.Combine(dataDir, "snapshots");
            _logger = logger;
            Directory.CreateDirectory(_snapshotsDir);
        }

        public FileSnapshotStore(string dataDir, ILogger<FileSnapshotStore<TState>>? logger = null)
        {
            _snapshotsDir = Path.Combine(dataDir, "snapshots");
            _logger = logger;
            Directory.CreateDirectory(_snapshotsDir);
        }

        // ── ISnapshotStore ────────────────────────────────────────────────────

        public async Task SaveSnapshotAsync(
            SnapshotRecord<TState> snapshot,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(snapshot);
            var streamDir = StreamDir(snapshot.StreamId);
            Directory.CreateDirectory(streamDir);

            var doc = new SnapDoc
            {
                SnapshotId = snapshot.SnapshotId,
                StreamId   = snapshot.StreamId,
                AtVersion  = snapshot.AtVersion,
                StateJson  = JsonSerializer.Serialize(snapshot.State),
                CreatedAt  = snapshot.CreatedAt.ToString("O")
            };

            var path = Path.Combine(streamDir, $"{CrossPlatformPath.SanitizeName(snapshot.SnapshotId)}.json");
            await WriteDocAsync(path, doc, cancellationToken).ConfigureAwait(false);
        }

        public async Task<SnapshotRecord<TState>?> TryLoadLatestAsync(
            string streamId,
            CancellationToken cancellationToken = default)
        {
            var streamDir = StreamDir(streamId);
            if (!Directory.Exists(streamDir)) return null;

            SnapshotRecord<TState>? best = null;
            foreach (var file in Directory.GetFiles(streamDir, "*.json"))
            {
                var doc = await ReadDocAsync(file, cancellationToken).ConfigureAwait(false);
                if (doc is null) continue;

                var record = TryToRecord(doc, file);
                if (record is null) continue;
                if (best is null || record.AtVersion > best.AtVersion)
                    best = record;
            }

            return best;
        }

        public async Task DeleteSnapshotsOlderThanAsync(
            string streamId,
            long olderThanVersion,
            CancellationToken cancellationToken = default)
        {
            var streamDir = StreamDir(streamId);
            if (!Directory.Exists(streamDir)) return;

            foreach (var file in Directory.GetFiles(streamDir, "*.json"))
            {
                var doc = await ReadDocAsync(file, cancellationToken).ConfigureAwait(false);
                if (doc is not null && doc.AtVersion < olderThanVersion)
                    File.Delete(file);
            }
        }

        public async Task<IReadOnlyList<SnapshotRecord<TState>>> ListSnapshotsAsync(
            string streamId,
            CancellationToken cancellationToken = default)
        {
            var streamDir = StreamDir(streamId);
            if (!Directory.Exists(streamDir))
                return Array.Empty<SnapshotRecord<TState>>();

            var list = new List<SnapshotRecord<TState>>();
            foreach (var file in Directory.GetFiles(streamDir, "*.json"))
            {
                var doc = await ReadDocAsync(file, cancellationToken).ConfigureAwait(false);
                if (doc is null)
                    continue;

                var record = TryToRecord(doc, file);
                if (record is not null)
                    list.Add(record);
            }

            list.Sort((a, b) => b.AtVersion.CompareTo(a.AtVersion)); // descending
            return list.AsReadOnly();
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string StreamDir(string streamId) =>
            Path.Combine(_snapshotsDir, CrossPlatformPath.SanitizeName(streamId));

        private SnapshotRecord<TState>? TryToRecord(SnapDoc doc, string path)
        {
            try
            {
                return new SnapshotRecord<TState>
                {
                    SnapshotId = doc.SnapshotId,
                    StreamId   = doc.StreamId,
                    AtVersion  = doc.AtVersion,
                    State      = JsonSerializer.Deserialize<TState>(doc.StateJson)!,
                    CreatedAt  = DateTimeOffset.Parse(doc.CreatedAt)
                };
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Snapshot store skipped corrupt snapshot record at {SnapshotPath}",
                    path);
                return null;
            }
        }

        private async Task<SnapDoc?> ReadDocAsync(string path, CancellationToken ct)
        {
            try
            {
                return await FileJsonDocumentStore.ReadAsync<SnapDoc>(path, cancellationToken: ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Snapshot store skipped corrupt snapshot document at {SnapshotPath}",
                    path);
                return null;
            }
        }

        private static async Task WriteDocAsync(string path, SnapDoc doc, CancellationToken ct)
            => await FileJsonDocumentStore.WriteAtomicAsync(path, doc, cancellationToken: ct).ConfigureAwait(false);
    }
}
