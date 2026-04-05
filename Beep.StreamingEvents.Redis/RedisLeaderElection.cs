using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="ILeaderElection"/>.</summary>
    public sealed class RedisLeaderElection : ILeaderElection
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();
        private readonly ConcurrentDictionary<string, string> _tokens = new(StringComparer.Ordinal);

        public RedisLeaderElection(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisLeaderElection(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task<bool> TryBecomeLeaderAsync(string resourceName, string instanceId, TimeSpan ttl, CancellationToken ct = default)
        {
            var key = $"beep:leader:{resourceName}";
            var token = Guid.NewGuid().ToString("N");
            var value = $"{instanceId}:{token}";
            var acquired = await Db.StringSetAsync(key, value, ttl, When.NotExists).ConfigureAwait(false);
            if (acquired) _tokens[$"{resourceName}|{instanceId}"] = token;
            return acquired;
        }

        public async Task ResignAsync(string resourceName, string instanceId, CancellationToken ct = default)
        {
            if (!_tokens.TryGetValue($"{resourceName}|{instanceId}", out var token)) return;
            var key = $"beep:leader:{resourceName}";
            const string lua = @"
                local v = redis.call('GET', KEYS[1])
                if v and string.find(v, ARGV[1], 1, true) then
                    return redis.call('DEL', KEYS[1])
                end return 0";
            await Db.ScriptEvaluateAsync(lua, new RedisKey[] { key }, new RedisValue[] { token }).ConfigureAwait(false);
            _tokens.TryRemove($"{resourceName}|{instanceId}", out _);
        }

        public async Task<string?> GetCurrentLeaderAsync(string resourceName, CancellationToken ct = default)
        {
            var value = (string?)(await Db.StringGetAsync($"beep:leader:{resourceName}").ConfigureAwait(false));
            return value?.Split(':')[0];
        }

        public async Task<bool> IsLeaderAsync(string resourceName, string instanceId, CancellationToken ct = default)
        {
            var value = (string?)(await Db.StringGetAsync($"beep:leader:{resourceName}").ConfigureAwait(false));
            return value?.StartsWith($"{instanceId}:", StringComparison.Ordinal) == true;
        }

        public async IAsyncEnumerable<LeadershipChangedEventArgs> WatchLeadershipAsync(string resourceName, [EnumeratorCancellation] CancellationToken ct = default)
        {
            string? lastLeader = null;
            while (!ct.IsCancellationRequested)
            {
                var current = await GetCurrentLeaderAsync(resourceName, ct).ConfigureAwait(false);
                if (current != lastLeader)
                {
                    var prev = lastLeader == null ? LeadershipState.Unknown
                             : string.IsNullOrEmpty(lastLeader) ? LeadershipState.Following
                             : LeadershipState.Leading;
                    var next = string.IsNullOrEmpty(current) ? LeadershipState.Following : LeadershipState.Leading;
                    yield return new LeadershipChangedEventArgs { PreviousState=prev, NewState=next, LeaderId=current, ResourceName=resourceName };
                    lastLeader = current;
                }
                await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
            }
        }

        public async Task<bool> RenewLeadershipAsync(string resourceName, string instanceId, TimeSpan ttl, CancellationToken ct = default)
        {
            if (!_tokens.TryGetValue($"{resourceName}|{instanceId}", out var token)) return false;
            var key = $"beep:leader:{resourceName}";
            const string lua = @"
                local v = redis.call('GET', KEYS[1])
                if v and string.find(v, ARGV[1], 1, true) then
                    return redis.call('PEXPIRE', KEYS[1], ARGV[2])
                end return 0";
            var result = await Db.ScriptEvaluateAsync(lua, new RedisKey[] { key }, new RedisValue[] { token, (long)ttl.TotalMilliseconds }).ConfigureAwait(false);
            return (long)result == 1;
        }
    }
}
