using System;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IDistributedLock"/> using TTL-guarded documents.
    /// </summary>
    public sealed class LiteDBDistributedLock : IDistributedLock
    {
        private sealed class LockDoc
        {
            [BsonId]
            public string LockName { get; set; }
            public string OwnerId { get; set; }
            public string LockToken { get; set; }
            public DateTime AcquiredAt { get; set; }
            public DateTime ExpiresAt { get; set; }
        }

        private readonly string _connectionString;
        private const string CollectionName = "_distributed_locks";

        public LiteDBDistributedLock(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.litedb")
                                ?? "Filename=beep_stream.litedb";
        }

        public LiteDBDistributedLock(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── IDistributedLock ──────────────────────────────────────────────────

        public Task<LockAcquireResult> TryAcquireAsync(
            string lockName, TimeSpan ttl, string ownerId,
            CancellationToken cancellationToken = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<LockDoc>(CollectionName);
            var now = DateTime.UtcNow;

            var existing = col.FindById(lockName);
            if (existing != null && now < existing.ExpiresAt)
                return Task.FromResult(LockAcquireResult.NotAcquired(existing.OwnerId));

            var token = Guid.NewGuid().ToString("N");
            var expiresAt = now.Add(ttl);

            col.Upsert(new LockDoc
            {
                LockName = lockName,
                OwnerId = ownerId,
                LockToken = token,
                AcquiredAt = now,
                ExpiresAt = expiresAt
            });

            return Task.FromResult(LockAcquireResult.Success(token, ownerId, new DateTimeOffset(expiresAt, TimeSpan.Zero)));
        }

        public Task ReleaseAsync(
            string lockName, string lockToken,
            CancellationToken cancellationToken = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<LockDoc>(CollectionName);
            var existing = col.FindById(lockName);
            if (existing != null && existing.LockToken == lockToken)
                col.Delete(lockName);

            return Task.CompletedTask;
        }

        public Task<bool> RenewAsync(
            string lockName, string lockToken, TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<LockDoc>(CollectionName);
            var existing = col.FindById(lockName);
            if (existing != null && existing.LockToken == lockToken)
            {
                existing.ExpiresAt = DateTime.UtcNow.Add(ttl);
                col.Update(existing);
                return Task.FromResult(true);
            }
            return Task.FromResult(false);
        }

        public Task<bool> IsHeldByAsync(
            string lockName, string ownerId,
            CancellationToken cancellationToken = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<LockDoc>(CollectionName);
            var existing = col.FindById(lockName);
            var held = existing != null && existing.OwnerId == ownerId && DateTime.UtcNow < existing.ExpiresAt;
            return Task.FromResult(held);
        }

        public Task<string> GetOwnerAsync(
            string lockName,
            CancellationToken cancellationToken = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<LockDoc>(CollectionName);
            var existing = col.FindById(lockName);
            if (existing != null && DateTime.UtcNow < existing.ExpiresAt)
                return Task.FromResult(existing.OwnerId);
            return Task.FromResult<string>(null);
        }
    }
}
