using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="ISnapshotStore{TState}"/>.
    /// Collection: <c>_snapshots</c>. TState is serialized as JSON via System.Text.Json.
    /// </summary>
    public sealed class LiteDBSnapshotStore<TState> : ISnapshotStore<TState>
    {
        private sealed class SnapDoc
        {
            [BsonId]
            public string SnapshotId { get; set; } = "";
            public string StreamId { get; set; } = "";
            public long AtVersion { get; set; }
            public string StateJson { get; set; } = "";
            public string CreatedAt { get; set; } = "";
        }

        private readonly LiteDatabase _db;
        private readonly ILiteCollection<SnapDoc> _col;

        public LiteDBSnapshotStore(BeepStreamConfigFile config)
        {
            var connStr = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                          ?? "Filename=beep_stream.db;Connection=shared";
            _db = new LiteDatabase(connStr);
            _col = _db.GetCollection<SnapDoc>("_snapshots");
            _col.EnsureIndex(x => x.StreamId);
        }

        public LiteDBSnapshotStore(LiteDatabase db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _col = _db.GetCollection<SnapDoc>("_snapshots");
            _col.EnsureIndex(x => x.StreamId);
        }

        // ── ISnapshotStore ────────────────────────────────────────────────────

        public Task SaveSnapshotAsync(
            SnapshotRecord<TState> snapshot,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(snapshot);
            _col.Upsert(new SnapDoc
            {
                SnapshotId = snapshot.SnapshotId,
                StreamId   = snapshot.StreamId,
                AtVersion  = snapshot.AtVersion,
                StateJson  = System.Text.Json.JsonSerializer.Serialize(snapshot.State),
                CreatedAt  = snapshot.CreatedAt.ToString("O")
            });
            return Task.CompletedTask;
        }

        public Task<SnapshotRecord<TState>?> TryLoadLatestAsync(
            string streamId,
            CancellationToken cancellationToken = default)
        {
            SnapDoc? best = null;
            foreach (var doc in _col.Find(d => d.StreamId == streamId))
            {
                if (best is null || doc.AtVersion > best.AtVersion)
                    best = doc;
            }
            return Task.FromResult(best is not null ? ToRecord(best) : (SnapshotRecord<TState>?)null);
        }

        public Task DeleteSnapshotsOlderThanAsync(
            string streamId,
            long olderThanVersion,
            CancellationToken cancellationToken = default)
        {
            _col.DeleteMany(d => d.StreamId == streamId && d.AtVersion < olderThanVersion);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<SnapshotRecord<TState>>> ListSnapshotsAsync(
            string streamId,
            CancellationToken cancellationToken = default)
        {
            var list = new List<SnapshotRecord<TState>>();
            foreach (var doc in _col.Find(d => d.StreamId == streamId))
                list.Add(ToRecord(doc));
            list.Sort((a, b) => b.AtVersion.CompareTo(a.AtVersion)); // descending
            return Task.FromResult<IReadOnlyList<SnapshotRecord<TState>>>(list.AsReadOnly());
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static SnapshotRecord<TState> ToRecord(SnapDoc doc) => new()
        {
            SnapshotId = doc.SnapshotId,
            StreamId   = doc.StreamId,
            AtVersion  = doc.AtVersion,
            State      = System.Text.Json.JsonSerializer.Deserialize<TState>(doc.StateJson)!,
            CreatedAt  = DateTimeOffset.Parse(doc.CreatedAt)
        };
    }
}
