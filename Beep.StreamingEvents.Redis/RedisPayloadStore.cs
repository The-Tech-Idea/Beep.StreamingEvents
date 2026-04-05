using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="IPayloadStore"/>.</summary>
    public sealed class RedisPayloadStore : IPayloadStore
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();
        private const string ExpiryIndexKey = "beep:payload:expiry:idx";

        public RedisPayloadStore(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisPayloadStore(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task<PayloadStoreEntry> StoreAsync(ReadOnlyMemory<byte> payload, string contentType, TimeSpan? ttl = null, CancellationToken ct = default)
        {
            var bytes = payload.ToArray();
            var entry = new PayloadStoreEntry { ContentType=contentType, SizeBytes=bytes.Length,
                Checksum=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                ExpiresAt=ttl.HasValue ? DateTimeOffset.UtcNow.Add(ttl.Value) : null };
            await Db.StringSetAsync($"beep:payload:{entry.ClaimId}", bytes, ttl).ConfigureAwait(false);
            var meta = JsonSerializer.Serialize(new { entry.ClaimId, entry.ContentType, entry.SizeBytes, entry.Checksum,
                StoredAt=entry.StoredAt.ToString("O"), ExpiresAt=entry.ExpiresAt?.ToString("O") });
            await Db.StringSetAsync($"beep:payload:meta:{entry.ClaimId}", meta, ttl).ConfigureAwait(false);
            if (entry.ExpiresAt.HasValue)
                await Db.SortedSetAddAsync(ExpiryIndexKey, entry.ClaimId, entry.ExpiresAt.Value.ToUnixTimeMilliseconds()).ConfigureAwait(false);
            return entry;
        }

        public async Task<ReadOnlyMemory<byte>?> RetrieveAsync(string claimId, CancellationToken ct = default)
        {
            var raw = await Db.StringGetAsync($"beep:payload:{claimId}").ConfigureAwait(false);
            return raw.HasValue ? (ReadOnlyMemory<byte>)(byte[])raw! : null;
        }

        public async Task<PayloadStoreEntry?> RetrieveMetadataAsync(string claimId, CancellationToken ct = default)
        {
            var json = (string?)(await Db.StringGetAsync($"beep:payload:meta:{claimId}").ConfigureAwait(false));
            if (json is null) return null;
            var doc = JsonSerializer.Deserialize<JsonElement>(json);
            return new PayloadStoreEntry
            {
                ClaimId=doc.GetProperty("ClaimId").GetString()!,
                ContentType=doc.GetProperty("ContentType").GetString()!,
                SizeBytes=doc.GetProperty("SizeBytes").GetInt64(),
                Checksum=doc.GetProperty("Checksum").GetString()!,
                StoredAt=DateTimeOffset.Parse(doc.GetProperty("StoredAt").GetString()!),
                ExpiresAt=doc.TryGetProperty("ExpiresAt", out var exp) && exp.ValueKind != JsonValueKind.Null
                    ? DateTimeOffset.Parse(exp.GetString()!) : null
            };
        }

        public async Task DeleteAsync(string claimId, CancellationToken ct = default)
        {
            await Db.KeyDeleteAsync(new RedisKey[] { $"beep:payload:{claimId}", $"beep:payload:meta:{claimId}" }).ConfigureAwait(false);
            await Db.SortedSetRemoveAsync(ExpiryIndexKey, claimId).ConfigureAwait(false);
        }

        public async Task<bool> ExistsAsync(string claimId, CancellationToken ct = default)
            => await Db.KeyExistsAsync($"beep:payload:{claimId}").ConfigureAwait(false);

        public async IAsyncEnumerable<PayloadStoreEntry> ListExpiredAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var expired = await Db.SortedSetRangeByScoreAsync(ExpiryIndexKey, double.NegativeInfinity, now).ConfigureAwait(false);
            foreach (var id in expired)
            {
                var meta = await RetrieveMetadataAsync(id!, ct).ConfigureAwait(false);
                if (meta is not null) yield return meta;
            }
        }

        public async Task<int> PurgeExpiredAsync(CancellationToken ct = default)
        {
            int count = 0;
            await foreach (var entry in ListExpiredAsync(ct).ConfigureAwait(false))
            {
                await DeleteAsync(entry.ClaimId, ct).ConfigureAwait(false);
                count++;
            }
            return count;
        }
    }
}
