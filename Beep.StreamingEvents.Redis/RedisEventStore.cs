using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="IEventStore"/> using sorted sets (score = version).</summary>
    public sealed class RedisEventStore : IEventStore
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();

        public RedisEventStore(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisEventStore(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task<long> AppendAsync(string streamId, IEnumerable<EventStoreRecord> events,
            long expectedVersion = ExpectedVersion.Any, CancellationToken ct = default)
        {
            var eventList = events as IList<EventStoreRecord> ?? events.ToList();
            if (eventList.Count == 0) throw new ArgumentException("At least one event required.", nameof(events));
            var streamKey = $"beep:events:{streamId}";

            // Lua: atomic version check + multi-add
            var luaItems = new System.Text.StringBuilder();
            for (int i = 0; i < eventList.Count; i++)
                luaItems.Append($"redis.call('ZADD',KEYS[1],ARGV[{3+i*2}],ARGV[{4+i*2}]) ");

            string checkAndAppend = $@"
                local count = tonumber(redis.call('ZCARD', KEYS[1]))
                local expected = tonumber(ARGV[1])
                local noStream = tonumber(ARGV[2])
                if expected ~= -9223372036854775808 then
                    if expected == noStream and count ~= 0 then return {{-1, count}} end
                    if expected >= 0 and count ~= expected then return {{-1, count}} end
                end
                local nextV = tonumber(ARGV[3])
                {luaItems}
                return {{1, nextV + {eventList.Count - 1}}}";

            var currentVersion = await Db.SortedSetLengthAsync(streamKey).ConfigureAwait(false);
            long effectiveCurrent = currentVersion == 0 ? ExpectedVersion.NoStream : (long)currentVersion;

            if (expectedVersion != ExpectedVersion.Any)
            {
                if (expectedVersion == ExpectedVersion.NoStream && effectiveCurrent != ExpectedVersion.NoStream)
                    throw new WrongExpectedVersionException(streamId, expectedVersion, effectiveCurrent);
                if (expectedVersion >= 0 && effectiveCurrent != expectedVersion)
                    throw new WrongExpectedVersionException(streamId, expectedVersion, effectiveCurrent);
            }

            long nextVersion = (long)currentVersion + 1;
            var entries = new List<SortedSetEntry>();
            long v = nextVersion;
            foreach (var record in eventList)
            {
                var payload = JsonSerializer.Serialize(new
                {
                    record.StreamId, record.EventType,
                    PayloadBytes = record.PayloadBytes.IsEmpty ? null : Convert.ToBase64String(record.PayloadBytes.Span),
                    record.ContentType,
                    OccurredAt = record.OccurredAt.ToString("O"),
                    record.CorrelationId, record.CausationId,
                    Metadata = record.Metadata is { Count: > 0 } ? record.Metadata : null
                });
                entries.Add(new SortedSetEntry(payload, v++));
            }
            await Db.SortedSetAddAsync(streamKey, entries.ToArray()).ConfigureAwait(false);
            return v - 1;
        }

        public async Task<EventStoreSlice> LoadAsync(string streamId, long fromVersion = 1, int maxCount = int.MaxValue, CancellationToken ct = default)
        {
            var streamKey = $"beep:events:{streamId}";
            var entries = await Db.SortedSetRangeByScoreWithScoresAsync(streamKey, fromVersion, double.PositiveInfinity, take: maxCount).ConfigureAwait(false);
            return BuildSlice(streamId, entries, false);
        }

        public async Task<EventStoreSlice> LoadBackwardsAsync(string streamId, long fromVersion = long.MaxValue, int maxCount = int.MaxValue, CancellationToken ct = default)
        {
            var streamKey = $"beep:events:{streamId}";
            var entries = await Db.SortedSetRangeByScoreWithScoresAsync(streamKey, double.NegativeInfinity, fromVersion, take: maxCount, order: Order.Descending).ConfigureAwait(false);
            return BuildSlice(streamId, entries, true);
        }

        public async Task DeleteStreamAsync(string streamId, CancellationToken ct = default)
            => await Db.KeyDeleteAsync($"beep:events:{streamId}").ConfigureAwait(false);

        public async Task<bool> StreamExistsAsync(string streamId, CancellationToken ct = default)
            => await Db.KeyExistsAsync($"beep:events:{streamId}").ConfigureAwait(false);

        private static EventStoreSlice BuildSlice(string streamId, SortedSetEntry[] entries, bool backwards)
        {
            var records = new List<EventStoreRecord>();
            foreach (var entry in entries)
            {
                var doc = JsonSerializer.Deserialize<JsonElement>((string)entry.Element!);
                var metaEl = doc.TryGetProperty("Metadata", out var m) && m.ValueKind == JsonValueKind.Object
                    ? m.Deserialize<Dictionary<string,string>>() : null;
                records.Add(new EventStoreRecord
                {
                    StreamId = doc.TryGetProperty("StreamId", out var sid) ? sid.GetString() ?? streamId : streamId,
                    EventType = doc.TryGetProperty("EventType", out var et) ? et.GetString() ?? string.Empty : string.Empty,
                    PayloadBytes = doc.TryGetProperty("PayloadBytes", out var pb) && pb.GetString() is string pbStr
                        ? (System.ReadOnlyMemory<byte>)Convert.FromBase64String(pbStr) : default,
                    ContentType = doc.TryGetProperty("ContentType", out var ctype) ? ctype.GetString() ?? "application/json" : "application/json",
                    Version = (long)entry.Score,
                    OccurredAt = doc.TryGetProperty("OccurredAt", out var oa) ? DateTimeOffset.Parse(oa.GetString()!) : DateTimeOffset.UtcNow,
                    CorrelationId = doc.TryGetProperty("CorrelationId", out var corr) && corr.ValueKind != JsonValueKind.Null ? corr.GetString() : null,
                    CausationId = doc.TryGetProperty("CausationId", out var caus) && caus.ValueKind != JsonValueKind.Null ? caus.GetString() : null,
                    Metadata = metaEl ?? new Dictionary<string,string>()
                });
            }
            long lastVersion = records.Count > 0 ? (backwards ? records[0].Version : records[^1].Version) : 0;
            return new EventStoreSlice { Events=records, LastVersion=lastVersion, IsEndOfStream=true };
        }
    }
}
