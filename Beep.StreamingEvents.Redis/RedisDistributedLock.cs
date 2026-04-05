using System;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="IDistributedLock"/>.</summary>
    public sealed class RedisDistributedLock : IDistributedLock
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();

        public RedisDistributedLock(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisDistributedLock(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task<LockAcquireResult> TryAcquireAsync(string lockName, TimeSpan ttl, string ownerId, CancellationToken ct = default)
        {
            var key = $"beep:lock:{lockName}";
            var token = Guid.NewGuid().ToString("N");
            var value = $"{ownerId}:{token}";
            var acquired = await Db.StringSetAsync(key, value, ttl, When.NotExists).ConfigureAwait(false);
            if (acquired) return LockAcquireResult.Success(token, ownerId, DateTimeOffset.UtcNow.Add(ttl));
            var existing = (string?)(await Db.StringGetAsync(key).ConfigureAwait(false));
            var existingOwner = existing?.Split(':')[0];
            return LockAcquireResult.NotAcquired(existingOwner ?? string.Empty);
        }

        public async Task ReleaseAsync(string lockName, string lockToken, CancellationToken ct = default)
        {
            var key = $"beep:lock:{lockName}";
            // Lua: only delete if token matches
            const string lua = @"
                local v = redis.call('GET', KEYS[1])
                if v and string.find(v, ARGV[1], 1, true) then
                    return redis.call('DEL', KEYS[1])
                end return 0";
            await Db.ScriptEvaluateAsync(lua, new RedisKey[] { key }, new RedisValue[] { lockToken }).ConfigureAwait(false);
        }

        public async Task<bool> RenewAsync(string lockName, string lockToken, TimeSpan ttl, CancellationToken ct = default)
        {
            var key = $"beep:lock:{lockName}";
            const string lua = @"
                local v = redis.call('GET', KEYS[1])
                if v and string.find(v, ARGV[1], 1, true) then
                    return redis.call('PEXPIRE', KEYS[1], ARGV[2])
                end return 0";
            var result = await Db.ScriptEvaluateAsync(lua, new RedisKey[] { key }, new RedisValue[] { lockToken, (long)ttl.TotalMilliseconds }).ConfigureAwait(false);
            return (long)result == 1;
        }

        public async Task<bool> IsHeldByAsync(string lockName, string ownerId, CancellationToken ct = default)
        {
            var value = (string?)(await Db.StringGetAsync($"beep:lock:{lockName}").ConfigureAwait(false));
            return value?.StartsWith($"{ownerId}:", StringComparison.Ordinal) == true;
        }

        public async Task<string?> GetOwnerAsync(string lockName, CancellationToken ct = default)
        {
            var value = (string?)(await Db.StringGetAsync($"beep:lock:{lockName}").ConfigureAwait(false));
            return value?.Split(':')[0];
        }
    }
}
