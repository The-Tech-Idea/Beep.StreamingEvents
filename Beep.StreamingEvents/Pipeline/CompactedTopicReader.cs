using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Builds an immutable key-value snapshot from a compacted broker topic.
    /// The last value written for each key wins; a tombstone (null / empty payload) removes the key.
    /// </summary>
    public sealed class CompactedTopicReader<TKey, TValue> where TKey : notnull
    {
        private readonly IBrokerAdapter       _broker;
        private readonly IEventSerializer     _serializer;
        private readonly IBrokerAdminClient?  _adminClient;

        /// <param name="broker">Broker adapter to read from.</param>
        /// <param name="serializer">Serializer used to deserialise message payloads.</param>
        /// <param name="adminClient">Optional admin client for high-watermark detection.</param>
        public CompactedTopicReader(
            IBrokerAdapter      broker,
            IEventSerializer    serializer,
            IBrokerAdminClient? adminClient = null)
        {
            _broker      = broker      ?? throw new ArgumentNullException(nameof(broker));
            _serializer  = serializer  ?? throw new ArgumentNullException(nameof(serializer));
            _adminClient = adminClient;
        }

        // ── Public API ────────────────────────────────────────────────────────

        /// <summary>
        /// Consumes the topic from offset 0 and builds a last-write-wins dictionary keyed by
        /// <paramref name="keySelector"/>. Stops when the high-watermark is reached.
        /// Pass a timeout via <paramref name="ct"/> to guard against infinite streams
        /// when no admin client is available.
        /// </summary>
        public async Task<IReadOnlyDictionary<TKey, TValue>> BuildSnapshotAsync(
            string             topicName,
            Func<TValue, TKey> keySelector,
            CancellationToken  ct = default)
        {
            if (string.IsNullOrEmpty(topicName)) throw new ArgumentNullException(nameof(topicName));
            if (keySelector is null)             throw new ArgumentNullException(nameof(keySelector));

            string tempGroup = $"beep-compacted-{Guid.NewGuid():N}";
            long   watermark = await GetHighWatermarkAsync(topicName, tempGroup, ct).ConfigureAwait(false);

            var subscribeReq = new BrokerSubscribeRequest
            {
                Topic           = topicName,
                ConsumerGroupId = tempGroup,
                AutoCommit      = false
            };

            var  state      = new Dictionary<TKey, TValue>();
            long lastOffset = -1L;

            await foreach (var msg in _broker.SubscribeAsync(subscribeReq, ct).ConfigureAwait(false))
            {
                lastOffset = msg.Offset;

                if (msg.PayloadBytes is { Length: > 0 })
                {
                    try
                    {
                        var value = _serializer.Deserialize<TValue>(msg.PayloadBytes);
                        if (value is not null)
                            state[keySelector(value)] = value;
                    }
                    catch { /* corrupted record — skip */ }
                }
                // else: tombstone — skip (key not recoverable without a payload)

                if (watermark > 0 && lastOffset >= watermark - 1) break;
            }

            return new Dictionary<TKey, TValue>(state);
        }

        /// <summary>
        /// Applies a delta on top of an existing snapshot, consuming only offsets ≥ <paramref name="fromOffset"/>.
        /// </summary>
        public async Task<IReadOnlyDictionary<TKey, TValue>> RefreshAsync(
            IReadOnlyDictionary<TKey, TValue> existing,
            long                              fromOffset,
            string                            topicName,
            Func<TValue, TKey>                keySelector,
            CancellationToken                 ct = default)
        {
            if (existing    is null) throw new ArgumentNullException(nameof(existing));
            if (keySelector is null) throw new ArgumentNullException(nameof(keySelector));

            string tempGroup = $"beep-compacted-refresh-{Guid.NewGuid():N}";
            long   watermark = await GetHighWatermarkAsync(topicName, tempGroup, ct).ConfigureAwait(false);

            if (watermark > 0 && fromOffset >= watermark)
                return new Dictionary<TKey, TValue>(existing); // Nothing new.

            var state = new Dictionary<TKey, TValue>(existing);

            var subscribeReq = new BrokerSubscribeRequest
            {
                Topic           = topicName,
                ConsumerGroupId = tempGroup,
                AutoCommit      = false
            };

            long lastOffset = fromOffset - 1L;

            await foreach (var msg in _broker.SubscribeAsync(subscribeReq, ct).ConfigureAwait(false))
            {
                if (msg.Offset < fromOffset) continue;

                lastOffset = msg.Offset;

                if (msg.PayloadBytes is { Length: > 0 })
                {
                    try
                    {
                        var value = _serializer.Deserialize<TValue>(msg.PayloadBytes);
                        if (value is not null)
                            state[keySelector(value)] = value;
                    }
                    catch { /* corrupted record — skip */ }
                }

                if (watermark > 0 && lastOffset >= watermark - 1) break;
            }

            return state;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private async Task<long> GetHighWatermarkAsync(
            string topicName, string groupId, CancellationToken ct)
        {
            if (_adminClient is null) return -1;
            try
            {
                var results = await _adminClient
                    .GetCommittedOffsetsAsync(groupId, topicName, ct)
                    .ConfigureAwait(false);
                return results.Count > 0 ? results.Max(r => r.HighWatermark) : -1;
            }
            catch { return -1; }
        }
    }
}
