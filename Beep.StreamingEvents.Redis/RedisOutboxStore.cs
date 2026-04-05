using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="IOutboxStore"/>.</summary>
    public sealed class RedisOutboxStore : IOutboxStore
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();
        private const string PendingKey = "beep:outbox:pending";

        public RedisOutboxStore(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisOutboxStore(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task InsertAsync(OutboxRecord record, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(record);
            var key = $"beep:outbox:{record.OutboxId}";
            await Db.HashSetAsync(key, new HashEntry[]
            {
                new("outboxId", record.OutboxId), new("idempotencyKey", record.IdempotencyKey ?? string.Empty),
                new("topic", record.Topic ?? string.Empty), new("eventType", record.EventType ?? string.Empty),
                new("eventId", record.EventId ?? string.Empty), new("contentType", record.ContentType ?? "application/json"),
                new("partitionKey", record.PartitionKey ?? string.Empty), new("correlationId", record.CorrelationId ?? string.Empty),
                new("createdAt", record.CreatedAt.ToString("O")), new("status", record.Status ?? "Pending"),
                new("attemptCount", record.AttemptCount.ToString()),
                new("payload", record.PayloadBytes is not null ? Convert.ToBase64String(record.PayloadBytes) : string.Empty)
            }).ConfigureAwait(false);
            await Db.SortedSetAddAsync(PendingKey, record.OutboxId, new DateTimeOffset(record.CreatedAt, TimeSpan.Zero).ToUnixTimeMilliseconds()).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<OutboxRecord>> FetchPendingAsync(int batchSize, CancellationToken ct = default)
        {
            var ids = await Db.SortedSetRangeByRankAsync(PendingKey, 0, batchSize - 1).ConfigureAwait(false);
            var results = new List<OutboxRecord>();
            foreach (var id in ids)
            {
                var d = (await Db.HashGetAllAsync($"beep:outbox:{id}").ConfigureAwait(false)).ToDictionary(h => (string)h.Name!, h => h.Value);
                if (d.Count > 0 && d.TryGetValue("status", out var s) && (string?)s == "Pending")
                    results.Add(RecordFromDict(d));
            }
            return results;
        }

        public async Task MarkDispatchedAsync(string outboxId, CancellationToken ct = default)
        {
            await Db.HashSetAsync($"beep:outbox:{outboxId}", new HashEntry[]
                { new("status", "Dispatched"), new("dispatchedAt", DateTimeOffset.UtcNow.ToString("O")) }).ConfigureAwait(false);
            await Db.SortedSetRemoveAsync(PendingKey, outboxId).ConfigureAwait(false);
        }

        public async Task MarkFailedAsync(string outboxId, string reason, CancellationToken ct = default)
        {
            var key = $"beep:outbox:{outboxId}";
            var curr = (string?)(await Db.HashGetAsync(key, "attemptCount").ConfigureAwait(false));
            int count = int.TryParse(curr, out var n) ? n + 1 : 1;
            await Db.HashSetAsync(key, new HashEntry[]
                { new("status", "Failed"), new("failedAt", DateTimeOffset.UtcNow.ToString("O")),
                  new("failureReason", reason), new("attemptCount", count.ToString()) }).ConfigureAwait(false);
        }

        public async Task AbandonStaleAsync(TimeSpan olderThan, CancellationToken ct = default)
        {
            var cutoff = DateTimeOffset.UtcNow.Subtract(olderThan).ToUnixTimeMilliseconds();
            var staleIds = await Db.SortedSetRangeByScoreAsync(PendingKey, double.NegativeInfinity, cutoff).ConfigureAwait(false);
            foreach (var id in staleIds)
            {
                await Db.HashSetAsync($"beep:outbox:{id}", "status", "Abandoned").ConfigureAwait(false);
                await Db.SortedSetRemoveAsync(PendingKey, id).ConfigureAwait(false);
            }
        }

        private static OutboxRecord RecordFromDict(Dictionary<string, RedisValue> d) => new()
        {
            OutboxId=d["outboxId"]!, IdempotencyKey=NullStr(d, "idempotencyKey"),
            Topic=NullStr(d, "topic"), EventType=NullStr(d, "eventType"), EventId=NullStr(d, "eventId"),
            ContentType=d.TryGetValue("contentType", out var ct2) ? (string?)ct2 ?? "application/json" : "application/json",
            PartitionKey=NullStr(d, "partitionKey"), CorrelationId=NullStr(d, "correlationId"),
            CreatedAt=DateTime.Parse((string?)d["createdAt"] ?? DateTime.UtcNow.ToString("O")),
            Status=d.TryGetValue("status", out var sts) ? (string?)sts ?? "Pending" : "Pending",
            AttemptCount=int.TryParse(d.TryGetValue("attemptCount", out var ac) ? (string?)ac : "0", out var n) ? n : 0,
            PayloadBytes=d.TryGetValue("payload", out var p) && !string.IsNullOrEmpty(p) ? Convert.FromBase64String(p!) : null
        };

        private static string? NullStr(Dictionary<string, RedisValue> d, string k)
            => d.TryGetValue(k, out var v) && !string.IsNullOrEmpty(v) ? (string?)v : null;
    }
}
