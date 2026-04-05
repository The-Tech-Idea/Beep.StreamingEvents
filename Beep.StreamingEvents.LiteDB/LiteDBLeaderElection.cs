using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="ILeaderElection"/> using a lease document per resource.
    /// </summary>
    public sealed class LiteDBLeaderElection : ILeaderElection
    {
        private sealed class LeaderDoc
        {
            [BsonId]
            public string ResourceName { get; set; }
            public string InstanceId { get; set; }
            public string LockToken { get; set; }
            public DateTime AcquiredAt { get; set; }
            public DateTime ExpiresAt { get; set; }
        }

        private readonly string _connectionString;
        private const string CollectionName = "_leader_election";

        private readonly ConcurrentDictionary<string, string> _leaderTokens = new(StringComparer.Ordinal);

        public LiteDBLeaderElection(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.litedb")
                                ?? "Filename=beep_stream.litedb";
        }

        public LiteDBLeaderElection(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── ILeaderElection ───────────────────────────────────────────────────

        public Task<bool> TryBecomeLeaderAsync(
            string resourceName, string instanceId, TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<LeaderDoc>(CollectionName);
            var now = DateTime.UtcNow;

            var existing = col.FindById(resourceName);
            if (existing != null && now < existing.ExpiresAt)
                return Task.FromResult(false);

            var token = Guid.NewGuid().ToString("N");
            col.Upsert(new LeaderDoc
            {
                ResourceName = resourceName,
                InstanceId = instanceId,
                LockToken = token,
                AcquiredAt = now,
                ExpiresAt = now.Add(ttl)
            });

            _leaderTokens[$"{resourceName}:{instanceId}"] = token;
            return Task.FromResult(true);
        }

        public Task ResignAsync(
            string resourceName, string instanceId,
            CancellationToken cancellationToken = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<LeaderDoc>(CollectionName);
            var existing = col.FindById(resourceName);
            if (existing != null && existing.InstanceId == instanceId)
                col.Delete(resourceName);
            _leaderTokens.TryRemove($"{resourceName}:{instanceId}", out _);
            return Task.CompletedTask;
        }

        public Task<string> GetCurrentLeaderAsync(
            string resourceName,
            CancellationToken cancellationToken = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<LeaderDoc>(CollectionName);
            var existing = col.FindById(resourceName);
            if (existing != null && DateTime.UtcNow < existing.ExpiresAt)
                return Task.FromResult(existing.InstanceId);
            return Task.FromResult<string>(null);
        }

        public Task<bool> IsLeaderAsync(
            string resourceName, string instanceId,
            CancellationToken cancellationToken = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<LeaderDoc>(CollectionName);
            var existing = col.FindById(resourceName);
            var isLeader = existing != null && existing.InstanceId == instanceId && DateTime.UtcNow < existing.ExpiresAt;
            return Task.FromResult(isLeader);
        }

        public async IAsyncEnumerable<LeadershipChangedEventArgs> WatchLeadershipAsync(
            string resourceName,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            string lastLeader = null;
            while (!cancellationToken.IsCancellationRequested)
            {
                var leader = await GetCurrentLeaderAsync(resourceName, cancellationToken).ConfigureAwait(false);
                if (leader != lastLeader)
                {
                    var prev = lastLeader == null ? LeadershipState.Unknown
                             : string.IsNullOrEmpty(lastLeader) ? LeadershipState.Following
                             : LeadershipState.Leading;
                    var next = string.IsNullOrEmpty(leader) ? LeadershipState.Following : LeadershipState.Leading;

                    yield return new LeadershipChangedEventArgs
                    {
                        PreviousState = prev,
                        NewState = next,
                        LeaderId = leader,
                        ResourceName = resourceName
                    };
                    lastLeader = leader;
                }
                await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            }
        }

        public Task<bool> RenewLeadershipAsync(
            string resourceName, string instanceId, TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<LeaderDoc>(CollectionName);
            var existing = col.FindById(resourceName);
            if (existing != null && existing.InstanceId == instanceId)
            {
                existing.ExpiresAt = DateTime.UtcNow.Add(ttl);
                col.Update(existing);
                return Task.FromResult(true);
            }
            return Task.FromResult(false);
        }
    }
}
