using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="ISagaStateStore{TState}"/>.</summary>
    public sealed class RedisSagaStateStore<TState> : ISagaStateStore<TState>
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();
        private const string StatusIndexPrefix = "beep:saga:status:";

        public RedisSagaStateStore(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisSagaStateStore(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task<SagaInstance<TState>?> LoadAsync(string sagaId, CancellationToken ct = default)
        {
            var d = (await Db.HashGetAllAsync($"beep:saga:{sagaId}").ConfigureAwait(false)).ToDictionary(h => (string)h.Name!, h => h.Value);
            return d.Count == 0 ? null : InstanceFromDict(d);
        }

        public async Task SaveAsync(SagaInstance<TState> instance, long expectedVersion, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(instance);
            var key = $"beep:saga:{instance.SagaId}";
            if (expectedVersion > 0)
            {
                // Lua CAS on version field
                const string lua = @"
                    local v = redis.call('HGET', KEYS[1], 'version')
                    if v == false or tonumber(v) == tonumber(ARGV[1]) then return 1 end return 0";
                var ok = (long)await Db.ScriptEvaluateAsync(lua, new RedisKey[]{key}, new RedisValue[]{expectedVersion}).ConfigureAwait(false);
                if (ok == 0) throw new SagaConcurrencyException(instance.SagaId, expectedVersion, -1);
            }
            long newVersion = expectedVersion >= 0 ? expectedVersion + 1 : 1;
            await Db.HashSetAsync(key, new HashEntry[]
            {
                new("sagaId", instance.SagaId!), new("sagaType", instance.SagaName ?? string.Empty),
                new("status", instance.Status.ToString()), new("version", newVersion.ToString()),
                new("state", JsonSerializer.Serialize(instance.State)),
                new("correlationId", instance.CorrelationId ?? string.Empty),
                new("startedAt", instance.StartedAt.ToString("O")), new("lastUpdatedAt", instance.LastUpdatedAt.ToString("O")),
                new("completedAt", instance.CompletedAt?.ToString("O") ?? string.Empty),
                new("failureReason", instance.FailureReason ?? string.Empty)
            }).ConfigureAwait(false);
            await Db.SetAddAsync($"{StatusIndexPrefix}{instance.Status}", instance.SagaId!).ConfigureAwait(false);
        }

        public async Task DeleteAsync(string sagaId, CancellationToken ct = default)
        {
            var d = (await Db.HashGetAllAsync($"beep:saga:{sagaId}").ConfigureAwait(false)).ToDictionary(h => (string)h.Name!, h => h.Value);
            if (d.TryGetValue("status", out var sts))
                await Db.SetRemoveAsync($"{StatusIndexPrefix}{sts}", sagaId).ConfigureAwait(false);
            await Db.KeyDeleteAsync($"beep:saga:{sagaId}").ConfigureAwait(false);
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListByStatusAsync(SagaStatus status, [EnumeratorCancellation] CancellationToken ct = default)
        {
            var ids = await Db.SetMembersAsync($"{StatusIndexPrefix}{status}").ConfigureAwait(false);
            foreach (var id in ids)
            {
                var d = (await Db.HashGetAllAsync($"beep:saga:{id}").ConfigureAwait(false)).ToDictionary(h => (string)h.Name!, h => h.Value);
                if (d.Count > 0) yield return InstanceFromDict(d);
            }
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListTimedOutAsync(DateTimeOffset before, [EnumeratorCancellation] CancellationToken ct = default)
        {
            var server = _mux.GetServer(_mux.GetEndPoints()[0]);
            foreach (var key in server.Keys(pattern: "beep:saga:*"))
            {
                var d = (await Db.HashGetAllAsync(key).ConfigureAwait(false)).ToDictionary(h => (string)h.Name!, h => h.Value);
                if (d.Count == 0) continue;
                if (!d.TryGetValue("completedAt", out var ta) || string.IsNullOrEmpty(ta)) continue;
                if (!DateTimeOffset.TryParse(ta!, out var timeout)) continue;
                if (timeout > before) continue;
                if (d.TryGetValue("status", out var s) && (s == "Completed" || s == "Failed" || s == "Compensated")) continue;
                yield return InstanceFromDict(d);
            }
        }

        private static SagaInstance<TState> InstanceFromDict(Dictionary<string, RedisValue> d) => new()
        {
            SagaId=d["sagaId"]!, SagaName=NullStr(d, "sagaType"),
            Status=Enum.Parse<SagaStatus>(d["status"]!),
            Version=long.TryParse(d.TryGetValue("version", out var v) ? (string?)v : "0", out var ver) ? ver : 0,
            State=JsonSerializer.Deserialize<TState>((string)d["state"]!)!,
            CorrelationId=NullStr(d, "correlationId"),
            StartedAt=DateTimeOffset.Parse(d.TryGetValue("startedAt", out var sa) ? (string?)sa ?? DateTimeOffset.UtcNow.ToString("O") : DateTimeOffset.UtcNow.ToString("O")),
            LastUpdatedAt=DateTimeOffset.Parse(d.TryGetValue("lastUpdatedAt", out var lua) ? (string?)lua ?? DateTimeOffset.UtcNow.ToString("O") : DateTimeOffset.UtcNow.ToString("O")),
            CompletedAt=d.TryGetValue("completedAt", out var ca) && !string.IsNullOrEmpty(ca) ? DateTimeOffset.Parse(ca!) : null,
            FailureReason=NullStr(d, "failureReason")
        };

        private static string? NullStr(Dictionary<string, RedisValue> d, string key)
            => d.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? (string?)v : null;
    }
}
