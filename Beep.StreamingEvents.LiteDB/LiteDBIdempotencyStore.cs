using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IIdempotencyStore"/> with automatic expiry eviction.
    /// Uses a <c>_idempotency</c> collection with TTL-based claim management.
    /// </summary>
    public sealed class LiteDBIdempotencyStore : IIdempotencyStore
    {
        private const string CollectionName = "_idempotency";
        private readonly string _connectionString;
        private LiteDatabase _db;

        public LiteDBIdempotencyStore(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                                ?? "Filename=beep_stream.db;Connection=shared";
            Initialize();
        }

        public LiteDBIdempotencyStore(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            Initialize();
        }

        private void Initialize()
        {
            _db = new LiteDatabase(_connectionString);
            var col = _db.GetCollection<IdempotencyDoc>(CollectionName);
            col.EnsureIndex(x => x.ExpiresAt);
        }

        public Task<bool> TryClaimAsync(string key, TimeSpan window, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<IdempotencyDoc>(CollectionName);
            var now = DateTime.UtcNow;

            // Lazy eviction of expired claims
            col.DeleteMany(x => x.ExpiresAt < now);

            var existing = col.FindById(key);
            if (existing is not null)
            {
                // Key exists and is not expired (eviction above removed expired ones)
                return Task.FromResult(false);
            }

            var doc = new IdempotencyDoc
            {
                IdempotencyKey = key,
                ClaimedAt = now,
                ExpiresAt = now + window,
                Status = "Claimed"
            };

            try
            {
                col.Insert(doc);
                return Task.FromResult(true);
            }
            catch (LiteException)
            {
                // Race condition — another thread inserted first
                return Task.FromResult(false);
            }
        }

        public Task ReleaseAsync(string key, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<IdempotencyDoc>(CollectionName);
            col.Delete(key);
            return Task.CompletedTask;
        }

        public Task<bool> IsSeenAsync(string key, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<IdempotencyDoc>(CollectionName);
            var doc = col.FindById(key);
            if (doc is null) return Task.FromResult(false);
            return Task.FromResult(doc.ExpiresAt > DateTime.UtcNow);
        }

        private class IdempotencyDoc
        {
            [BsonId]
            public string IdempotencyKey { get; set; }
            public DateTime ClaimedAt { get; set; }
            public DateTime ExpiresAt { get; set; }
            public string Status { get; set; }
        }
    }
}
