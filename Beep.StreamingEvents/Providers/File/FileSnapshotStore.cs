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

        public FileSnapshotStore(BeepStreamConfigFile config)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _snapshotsDir = Path.Combine(dataDir, "snapshots");
            Directory.CreateDirectory(_snapshotsDir);
        }

        public FileSnapshotStore(string dataDir)
        {
            _snapshotsDir = Path.Combine(dataDir, "snapshots");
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

            SnapDoc? best = null;
            foreach (var file in Directory.GetFiles(streamDir, "*.json"))
            {
                var doc = await ReadDocAsync(file, cancellationToken).ConfigureAwait(false);
                if (doc is null) continue;
                if (best is null || doc.AtVersion > best.AtVersion)
                    best = doc;
            }

            return best is not null ? ToRecord(best) : null;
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
                if (doc is not null)
                    list.Add(ToRecord(doc));
            }

            list.Sort((a, b) => b.AtVersion.CompareTo(a.AtVersion)); // descending
            return list.AsReadOnly();
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string StreamDir(string streamId) =>
            Path.Combine(_snapshotsDir, CrossPlatformPath.SanitizeName(streamId));

        private static SnapshotRecord<TState> ToRecord(SnapDoc doc) => new()
        {
            SnapshotId = doc.SnapshotId,
            StreamId   = doc.StreamId,
            AtVersion  = doc.AtVersion,
            State      = JsonSerializer.Deserialize<TState>(doc.StateJson)!,
            CreatedAt  = DateTimeOffset.Parse(doc.CreatedAt)
        };

        private static async Task<SnapDoc?> ReadDocAsync(string path, CancellationToken ct)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
                return await JsonSerializer.DeserializeAsync<SnapDoc>(stream, cancellationToken: ct).ConfigureAwait(false);
            }
            catch { return null; }
        }

        private static async Task WriteDocAsync(string path, SnapDoc doc, CancellationToken ct)
        {
            var tmp = path + ".tmp";
            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, doc, cancellationToken: ct).ConfigureAwait(false);
            }
            File.Move(tmp, path, overwrite: true);
        }
    }
}
