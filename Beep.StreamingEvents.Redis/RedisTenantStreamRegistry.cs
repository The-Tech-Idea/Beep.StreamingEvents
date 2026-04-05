using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="ITenantStreamRegistry"/>.</summary>
    public sealed class RedisTenantStreamRegistry : ITenantStreamRegistry
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();
        private const string ActiveSetKey = "beep:tenant:active";
        private const string EventListKey = "beep:tenant:events";
        private const int MaxEventListLength = 500;

        public RedisTenantStreamRegistry(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisTenantStreamRegistry(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task RegisterAsync(TenantStreamContext context, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(context);
            await Db.HashSetAsync($"beep:tenant:{context.TenantId}", new HashEntry[]
            {
                new("tenantId", context.TenantId), new("tenantName", context.TenantName ?? string.Empty),
                new("isActive", context.IsActive ? "true" : "false"),
                new("createdAt", context.CreatedAt.ToString("O")),
                new("quota", context.Quota is not null ? JsonSerializer.Serialize(context.Quota) : string.Empty)
            }).ConfigureAwait(false);
            await Db.SetAddAsync(ActiveSetKey, context.TenantId).ConfigureAwait(false);
            PushEvent(context.TenantId, "Registered");
        }

        public async Task<TenantStreamContext?> GetAsync(string tenantId, CancellationToken ct = default)
        {
            var d = (await Db.HashGetAllAsync($"beep:tenant:{tenantId}").ConfigureAwait(false)).ToDictionary(h => (string)h.Name!, h => h.Value);
            return d.Count == 0 ? null : ContextFromDict(d);
        }

        public async Task<IReadOnlyList<TenantStreamContext>> ListActiveAsync(CancellationToken ct = default)
        {
            var ids = await Db.SetMembersAsync(ActiveSetKey).ConfigureAwait(false);
            var list = new List<TenantStreamContext>();
            foreach (var id in ids)
            {
                var c = await GetAsync(id!, ct).ConfigureAwait(false);
                if (c is not null) list.Add(c);
            }
            return list;
        }

        public async Task SuspendAsync(string tenantId, string reason, CancellationToken ct = default)
        {
            await Db.HashSetAsync($"beep:tenant:{tenantId}", new HashEntry[] { new("isActive", "false"), new("suspendedAt", DateTimeOffset.UtcNow.ToString("O")), new("suspensionReason", reason ?? string.Empty) }).ConfigureAwait(false);
            await Db.SetRemoveAsync(ActiveSetKey, tenantId).ConfigureAwait(false);
            PushEvent(tenantId, "Suspended");
        }

        public async Task ActivateAsync(string tenantId, CancellationToken ct = default)
        {
            await Db.HashSetAsync($"beep:tenant:{tenantId}", "isActive", "true").ConfigureAwait(false);
            await Db.SetAddAsync(ActiveSetKey, tenantId).ConfigureAwait(false);
            PushEvent(tenantId, "Activated");
        }

        public async Task RetireAsync(string tenantId, CancellationToken ct = default)
        {
            await Db.HashSetAsync($"beep:tenant:{tenantId}", "isActive", "false").ConfigureAwait(false);
            await Db.SetRemoveAsync(ActiveSetKey, tenantId).ConfigureAwait(false);
            PushEvent(tenantId, "Retired");
        }

        public async IAsyncEnumerable<TenantStreamEvent> StreamLifecycleEventsAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            long lastIndex = 0;
            while (!ct.IsCancellationRequested)
            {
                var total = await Db.ListLengthAsync(EventListKey).ConfigureAwait(false);
                while (lastIndex < total)
                {
                    var json = (string?)(await Db.ListGetByIndexAsync(EventListKey, lastIndex).ConfigureAwait(false));
                    if (json is not null)
                    {
                        var evt = JsonSerializer.Deserialize<TenantStreamEvent>(json);
                        if (evt is not null) yield return evt;
                    }
                    lastIndex++;
                }
                await Task.Delay(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
            }
        }

        public async Task<bool> IsTenantActiveAsync(string tenantId, CancellationToken ct = default)
            => await Db.SetContainsAsync(ActiveSetKey, tenantId).ConfigureAwait(false);

        private void PushEvent(string tenantId, string eventType)
        {
            var evt = JsonSerializer.Serialize(new TenantStreamEvent { TenantId=tenantId, EventType=eventType, OccurredAt=DateTimeOffset.UtcNow });
            var db = Db;
            db.ListRightPushAsync(EventListKey, evt);
            db.ListTrimAsync(EventListKey, -MaxEventListLength, -1);
        }

        private static TenantStreamContext ContextFromDict(Dictionary<string, RedisValue> d) => new()
        {
            TenantId=(string)d["tenantId"]!, TenantName=NullStr(d, "tenantName"),
            IsActive=d.TryGetValue("isActive", out var isa) ? (string?)isa == "true" : true,
            CreatedAt=d.TryGetValue("createdAt", out var cat) && !string.IsNullOrEmpty((string?)cat) ? DateTimeOffset.Parse((string?)cat!) : DateTimeOffset.UtcNow,
            SuspendedAt=d.TryGetValue("suspendedAt", out var sa) && !string.IsNullOrEmpty((string?)sa) ? DateTimeOffset.Parse((string?)sa!) : null,
            SuspensionReason=NullStr(d, "suspensionReason"),
            Quota=d.TryGetValue("quota", out var q) && !string.IsNullOrEmpty((string?)q) ? JsonSerializer.Deserialize<TenantQuotaPolicy>((string?)q!) : null
        };

        private static string? NullStr(Dictionary<string, RedisValue> d, string key)
            => d.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? (string?)v : null;
    }
}
