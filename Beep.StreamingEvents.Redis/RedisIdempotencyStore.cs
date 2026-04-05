using System;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="IIdempotencyStore"/>.</summary>
    public sealed class RedisIdempotencyStore : IIdempotencyStore
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();

        public RedisIdempotencyStore(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisIdempotencyStore(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task<bool> TryClaimAsync(string idempotencyKey, TimeSpan window, CancellationToken ct = default)
        {
            var key = $"beep:idem:{idempotencyKey}";
            return await Db.StringSetAsync(key, "1", window, When.NotExists).ConfigureAwait(false);
        }

        public async Task ReleaseAsync(string idempotencyKey, CancellationToken ct = default)
        {
            await Db.KeyDeleteAsync($"beep:idem:{idempotencyKey}").ConfigureAwait(false);
        }

        public async Task<bool> IsSeenAsync(string idempotencyKey, CancellationToken ct = default)
        {
            return await Db.KeyExistsAsync($"beep:idem:{idempotencyKey}").ConfigureAwait(false);
        }
    }
}
