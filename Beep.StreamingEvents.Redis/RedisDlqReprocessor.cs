using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="IDlqReprocessor"/>. Reads from the shared beep:dlq:* keyspace.</summary>
    public sealed class RedisDlqReprocessor : IDlqReprocessor
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();

        public RedisDlqReprocessor(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisDlqReprocessor(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task<DlqReprocessResult> ReprocessAsync(DlqReprocessRequest request, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            int requeued = 0, skipped = 0, failed = 0;
            var idxKey = $"beep:dlq:idx:{request.DlqTopicName}";
            var ids = await Db.SortedSetRangeByRankAsync(idxKey, 0, request.MaxMessages - 1).ConfigureAwait(false);
            foreach (var id in ids)
            {
                try
                {
                    var d = (await Db.HashGetAllAsync($"beep:dlq:msg:{id}").ConfigureAwait(false)).ToDictionary(h => (string)h.Name!, h => h.Value);
                    if (d.Count == 0) { skipped++; continue; }
                    if (d.TryGetValue("status", out var sts) && (string?)sts == "Discarded") { skipped++; continue; }
                    await Db.HashSetAsync($"beep:dlq:msg:{id}", "status", "PendingReplay").ConfigureAwait(false);
                    requeued++;
                }
                catch { failed++; }
            }
            return new DlqReprocessResult { Reprocessed=requeued, Skipped=skipped, Failed=failed };
        }

        public async IAsyncEnumerable<DlqEnvelope<object>> PeekAsync(string dlqTopic, int maxMessages = 20, [EnumeratorCancellation] CancellationToken ct = default)
        {
            var idxKey = $"beep:dlq:idx:{dlqTopic}";
            var ids = await Db.SortedSetRangeByRankAsync(idxKey, 0, maxMessages - 1, Order.Descending).ConfigureAwait(false);
            foreach (var id in ids)
            {
                var d = (await Db.HashGetAllAsync($"beep:dlq:msg:{id}").ConfigureAwait(false)).ToDictionary(h => (string)h.Name!, h => h.Value);
                if (d.Count == 0) continue;
                object? payload = null;
                if (d.TryGetValue("payload", out var p) && !string.IsNullOrEmpty((string?)p))
                    payload = Convert.FromBase64String((string?)p!);
                var lfa = d.TryGetValue("deadLetteredAt", out var dla) && !string.IsNullOrEmpty((string?)dla)
                    ? DateTimeOffset.Parse((string?)dla!) : DateTimeOffset.UtcNow;
                var rc = d.TryGetValue("retryCount", out var rcv) && int.TryParse((string?)rcv, out var rcN) ? rcN : 0;
                yield return new DlqEnvelope<object>
                {
                    OriginalEventId=NullStr(d,"originalEventId") ?? string.Empty,
                    OriginalTopic=NullStr(d,"originalTopic") ?? string.Empty,
                    FailureReason=NullStr(d,"failureReason") ?? string.Empty,
                    RetryCount=rc, LastFailureAt=lfa, OriginalPayload=payload!,
                    OriginalHeaders=d.TryGetValue("headers", out var hv) && !string.IsNullOrEmpty((string?)hv)
                        ? JsonSerializer.Deserialize<Dictionary<string,string>>((string?)hv!) ?? new() : new()
                };
            }
        }

        public async Task<int> PurgeAsync(string dlqTopic, Func<DlqEnvelope<object>, bool>? filter = null, CancellationToken ct = default)
        {
            var idxKey = $"beep:dlq:idx:{dlqTopic}";
            var ids = await Db.SortedSetRangeByRankAsync(idxKey, 0, -1).ConfigureAwait(false);
            int count = 0;
            foreach (var id in ids)
            {
                if (filter is not null)
                {
                    var d = (await Db.HashGetAllAsync($"beep:dlq:msg:{id}").ConfigureAwait(false)).ToDictionary(h => (string)h.Name!, h => h.Value);
                    var lfa = d.TryGetValue("deadLetteredAt", out var dla) && !string.IsNullOrEmpty((string?)dla)
                        ? DateTimeOffset.Parse((string?)dla!) : DateTimeOffset.UtcNow;
                    var env = new DlqEnvelope<object> { OriginalEventId=string.Empty, OriginalTopic=string.Empty, FailureReason=string.Empty, RetryCount=0, LastFailureAt=lfa, OriginalPayload=null!, OriginalHeaders=new Dictionary<string, string>() };
                    if (!filter(env)) continue;
                }
                await Db.KeyDeleteAsync($"beep:dlq:msg:{id}").ConfigureAwait(false);
                await Db.SortedSetRemoveAsync(idxKey, id).ConfigureAwait(false);
                count++;
            }
            return count;
        }

        public async Task<long> GetDlqDepthAsync(string dlqTopic, CancellationToken ct = default)
            => await Db.SortedSetLengthAsync($"beep:dlq:idx:{dlqTopic}").ConfigureAwait(false);

        private static string? NullStr(Dictionary<string, RedisValue> d, string key)
            => d.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? (string?)v : null;
    }
}
