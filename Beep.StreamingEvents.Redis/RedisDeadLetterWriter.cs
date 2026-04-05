using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="IDeadLetterWriter"/>.</summary>
    public sealed class RedisDeadLetterWriter : IDeadLetterWriter
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();

        public RedisDeadLetterWriter(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisDeadLetterWriter(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task WriteAsync(DeadLetterRecord record, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(record);
            var msgKey = $"beep:dlq:msg:{record.DeadLetterId}";
            await Db.HashSetAsync(msgKey, new HashEntry[]
            {
                new("deadLetterId", record.DeadLetterId), new("originalEventId", record.OriginalEventId ?? string.Empty),
                new("originalTopic", record.OriginalTopic ?? string.Empty), new("deadLetterTopic", record.DeadLetterTopic ?? string.Empty),
                new("consumerGroup", record.ConsumerGroup ?? string.Empty), new("failureReason", record.FailureReason ?? string.Empty),
                new("failureCategory", record.FailureCategory ?? string.Empty), new("attemptCount", record.AttemptCount.ToString()),
                new("firstFailedAt", record.FirstFailedAt.ToString("O")), new("deadLetteredAt", record.DeadLetteredAt.ToString("O")),
                new("status", record.Status ?? "Quarantined"),
                new("payload", record.OriginalPayloadBytes is not null ? Convert.ToBase64String(record.OriginalPayloadBytes) : string.Empty),
                new("headers", record.OriginalHeaders is not null ? JsonSerializer.Serialize(record.OriginalHeaders) : string.Empty)
            }).ConfigureAwait(false);
            var idxKey = $"beep:dlq:idx:{record.DeadLetterTopic}";
            await Db.SortedSetAddAsync(idxKey, record.DeadLetterId, new DateTimeOffset(record.DeadLetteredAt, TimeSpan.Zero).ToUnixTimeMilliseconds()).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<DeadLetterRecord>> QueryAsync(string topic, int maxRecords = 100, CancellationToken ct = default)
        {
            var idxKey = $"beep:dlq:idx:{topic}";
            var ids = await Db.SortedSetRangeByRankAsync(idxKey, 0, maxRecords - 1, Order.Descending).ConfigureAwait(false);
            var results = new List<DeadLetterRecord>();
            foreach (var id in ids)
            {
                var d = (await Db.HashGetAllAsync($"beep:dlq:msg:{id}").ConfigureAwait(false)).ToDictionary(h => (string)h.Name!, h => h.Value);
                if (d.Count > 0) results.Add(RecordFromDict(d));
            }
            return results;
        }

        public async Task ReplayAsync(string deadLetterId, CancellationToken ct = default)
            => await Db.HashSetAsync($"beep:dlq:msg:{deadLetterId}", "status", "PendingReplay").ConfigureAwait(false);

        public async Task DiscardAsync(string deadLetterId, CancellationToken ct = default)
        {
            var d = (await Db.HashGetAllAsync($"beep:dlq:msg:{deadLetterId}").ConfigureAwait(false)).ToDictionary(h => (string)h.Name!, h => h.Value);
            if (d.TryGetValue("deadLetterTopic", out var topic))
                await Db.SortedSetRemoveAsync($"beep:dlq:idx:{topic}", deadLetterId).ConfigureAwait(false);
            await Db.KeyDeleteAsync($"beep:dlq:msg:{deadLetterId}").ConfigureAwait(false);
        }

        private static DeadLetterRecord RecordFromDict(Dictionary<string, RedisValue> d) => new()
        {
            DeadLetterId=d["deadLetterId"]!, OriginalEventId=NullableStr(d, "originalEventId"),
            OriginalTopic=NullableStr(d, "originalTopic"), DeadLetterTopic=NullableStr(d, "deadLetterTopic"),
            ConsumerGroup=NullableStr(d, "consumerGroup"), FailureReason=NullableStr(d, "failureReason"),
            FailureCategory=NullableStr(d, "failureCategory"),
            AttemptCount=int.TryParse(d.TryGetValue("attemptCount", out var ac) ? (string?)ac : "0", out var n) ? n : 0,
            FirstFailedAt=DateTime.Parse((string?)d["firstFailedAt"] ?? DateTime.UtcNow.ToString("O")),
            DeadLetteredAt=DateTime.Parse((string?)d["deadLetteredAt"] ?? DateTime.UtcNow.ToString("O")),
            Status=d.TryGetValue("status", out var sts) ? (string?)sts : "Quarantined",
            OriginalPayloadBytes=d.TryGetValue("payload", out var p) && !string.IsNullOrEmpty((string?)p) ? Convert.FromBase64String((string)p!) : null,
            OriginalHeaders=d.TryGetValue("headers", out var h) && !string.IsNullOrEmpty((string?)h) ? JsonSerializer.Deserialize<Dictionary<string,string>>((string)h!) : null
        };

        private static string? NullableStr(Dictionary<string, RedisValue> d, string key)
            => d.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? (string?)v : null;
    }
}
