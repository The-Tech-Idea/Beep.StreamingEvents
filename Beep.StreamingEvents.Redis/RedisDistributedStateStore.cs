using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="IDistributedStreamStateStore{T}"/>.</summary>
    public sealed class RedisDistributedStateStore<T> : IDistributedStreamStateStore<T>
    {
        private readonly IConnectionMultiplexer _mux;
        private readonly StreamStateStoreOptions _options;
        private IDatabase Db => _mux.GetDatabase();

        public RedisDistributedStateStore(BeepStreamConfigFile config, StreamStateStoreOptions? options = null)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379", options) { }

        public RedisDistributedStateStore(string connectionString, StreamStateStoreOptions? options = null)
        {
            _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));
            _options = options ?? new StreamStateStoreOptions();
        }

        private string Pk(string key) =>
            string.IsNullOrEmpty(_options.KeyPrefix) ? $"beep:state:{key}" : $"beep:state:{_options.KeyPrefix}:{key}";

        private static StateStoreEntry<T>? FromHash(string rawKey, HashEntry[] fields)
        {
            var d = fields.ToDictionary();
            if (!d.TryGetValue("value_json", out var vj) || !vj.HasValue) return null;
            var expiresAt = d.TryGetValue("expires_at", out var ea) && ea.HasValue && !string.IsNullOrEmpty(ea)
                ? DateTimeOffset.Parse((string)ea!) : (DateTimeOffset?)null;
            if (expiresAt.HasValue && DateTimeOffset.UtcNow > expiresAt.Value) return null;
            long version = d.TryGetValue("version", out var ver) && long.TryParse((string?)ver, out var lv) ? lv : 0;
            var updatedAt = d.TryGetValue("updated_at", out var ua) && ua.HasValue
                ? DateTimeOffset.Parse((string)ua!) : DateTimeOffset.UtcNow;
            return new StateStoreEntry<T>
            {
                Key = rawKey, Value = JsonSerializer.Deserialize<T>((string)vj!)!,
                Version = version, UpdatedAt = updatedAt, ExpiresAt = expiresAt
            };
        }

        public async Task<StateStoreEntry<T>> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            var pk = Pk(key);
            var fields = await Db.HashGetAllAsync(pk).ConfigureAwait(false);
            if (fields.Length == 0) return null!;
            var entry = FromHash(key, fields);
            if (entry is null) { await Db.KeyDeleteAsync(pk).ConfigureAwait(false); return null!; }
            return entry;
        }

        public async Task<StateStoreEntry<T>> SetAsync(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
        {
            var pk = Pk(key);
            var now = DateTimeOffset.UtcNow;
            var effective = ttl ?? _options.DefaultTtl;
            var expiresAt = effective.HasValue ? now.Add(effective.Value) : (DateTimeOffset?)null;
            var valueJson = JsonSerializer.Serialize(value);
            // Atomic HSET + HINCRBY via Lua
            const string lua = @"
                local v = redis.call('HINCRBY', KEYS[1], 'version', 1)
                redis.call('HSET', KEYS[1], 'value_json', ARGV[1], 'updated_at', ARGV[2], 'expires_at', ARGV[3])
                if tonumber(ARGV[4]) > 0 then redis.call('PEXPIRE', KEYS[1], ARGV[4]) end
                return v";
            var millis = effective.HasValue ? (long)effective.Value.TotalMilliseconds : 0L;
            var newVer = (long)await Db.ScriptEvaluateAsync(lua, new RedisKey[] { pk },
                new RedisValue[] { valueJson, now.ToString("O"), expiresAt?.ToString("O") ?? string.Empty, millis }).ConfigureAwait(false);
            return new StateStoreEntry<T> { Key = key, Value = value, Version = newVer, UpdatedAt = now, ExpiresAt = expiresAt };
        }

        public async Task<StateStoreEntry<T>> SetIfVersionAsync(string key, T value, long expectedVersion, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
        {
            var pk = Pk(key);
            var now = DateTimeOffset.UtcNow;
            var effective = ttl ?? _options.DefaultTtl;
            var expiresAt = effective.HasValue ? now.Add(effective.Value) : (DateTimeOffset?)null;
            var valueJson = JsonSerializer.Serialize(value);
            var millis = effective.HasValue ? (long)effective.Value.TotalMilliseconds : 0L;
            const string lua = @"
                local cur = redis.call('HGET', KEYS[1], 'version')
                local curv = tonumber(cur or '0')
                if curv ~= tonumber(ARGV[5]) then return -1 end
                local nv = curv + 1
                redis.call('HSET', KEYS[1], 'value_json', ARGV[1], 'version', tostring(nv), 'updated_at', ARGV[2], 'expires_at', ARGV[3])
                if tonumber(ARGV[4]) > 0 then redis.call('PEXPIRE', KEYS[1], ARGV[4]) end
                return nv";
            var result = (long)await Db.ScriptEvaluateAsync(lua, new RedisKey[] { pk },
                new RedisValue[] { valueJson, now.ToString("O"), expiresAt?.ToString("O") ?? string.Empty, millis, expectedVersion }).ConfigureAwait(false);
            if (result == -1) throw new OptimisticConcurrencyException(key, expectedVersion, -1);
            return new StateStoreEntry<T> { Key = key, Value = value, Version = result, UpdatedAt = now, ExpiresAt = expiresAt };
        }

        public async Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
            => await Db.KeyDeleteAsync(Pk(key)).ConfigureAwait(false);

        public async Task<bool> DeleteIfVersionAsync(string key, long expectedVersion, CancellationToken cancellationToken = default)
        {
            const string lua = @"
                local cur = redis.call('HGET', KEYS[1], 'version')
                if tostring(tonumber(cur or '-1')) == tostring(tonumber(ARGV[1])) then
                    redis.call('DEL', KEYS[1]) return 1 end return 0";
            var result = (long)await Db.ScriptEvaluateAsync(lua, new RedisKey[] { Pk(key) }, new RedisValue[] { expectedVersion }).ConfigureAwait(false);
            return result == 1;
        }

        public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
        {
            var fields = await Db.HashGetAsync(Pk(key), new RedisValue[] { "value_json", "expires_at" }).ConfigureAwait(false);
            if (!fields[0].HasValue) return false;
            if (fields[1].HasValue && !string.IsNullOrEmpty(fields[1]) && DateTimeOffset.TryParse(fields[1], out var exp))
                return DateTimeOffset.UtcNow <= exp;
            return true;
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> ScanAsync(string prefix, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var server = _mux.GetServer(_mux.GetEndPoints()[0]);
            var pattern = Pk(prefix) + "*";
            foreach (var redisKey in server.Keys(pattern: pattern))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var rawKey = ((string)redisKey!).Replace($"beep:state:{_options.KeyPrefix}:", string.Empty).Replace("beep:state:", string.Empty);
                var fields = await Db.HashGetAllAsync(redisKey).ConfigureAwait(false);
                var entry = FromHash(rawKey, fields);
                if (entry is not null) yield return entry;
            }
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> WatchAsync(
            string key, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var pk = Pk(key);
            long lastVersion = -1;
            while (!cancellationToken.IsCancellationRequested)
            {
                var fields = await Db.HashGetAllAsync(pk).ConfigureAwait(false);
                if (fields.Length > 0)
                {
                    var entry = FromHash(key, fields);
                    if (entry is not null && entry.Version != lastVersion)
                    {
                        lastVersion = entry.Version;
                        yield return entry;
                    }
                }
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
