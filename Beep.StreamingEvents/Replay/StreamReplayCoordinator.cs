using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Replays events from a broker topic, with optional offset/timestamp positioning,
    /// speed throttling, and event-type filtering.
    /// </summary>
    /// <remarks>
    /// <para><b>R3-P5-03 G-3 — interceptor chain bypass:</b> Replay does <em>not</em>
    /// run the <c>ConsumerInterceptorChain</c>. Encrypted or claim-check messages are
    /// delivered as raw bytes. Business logic performing replay-based migration must
    /// either wrap the handler with interceptor logic or decrypt/restore externally.</para>
    /// <para><b>R3-P5-03 G-7 — null admin client:</b> When <c>IBrokerAdminClient</c>
    /// is null, offset positioning is skipped and <c>GetHighWatermarkAsync</c> returns
    /// −1. The loop runs until <c>MaxMessages</c> or manual cancellation.</para>
    /// </remarks>
    public sealed class StreamReplayCoordinator : IStreamReplayer
    {
        private readonly IBrokerAdapter       _broker;
        private readonly IEventSerializer     _serializer;
        private readonly IBrokerAdminClient?  _adminClient;
        private readonly ILogger<StreamReplayCoordinator>? _logger;

        public StreamReplayCoordinator(
            IBrokerAdapter      broker,
            IEventSerializer    serializer,
            IBrokerAdminClient? adminClient = null,
            ILogger<StreamReplayCoordinator>? logger = null)
        {
            _broker      = broker      ?? throw new ArgumentNullException(nameof(broker));
            _serializer  = serializer  ?? throw new ArgumentNullException(nameof(serializer));
            _adminClient = adminClient;
            _logger      = logger;
        }

        // ── IStreamReplayer ───────────────────────────────────────────────────

        /// <inheritdoc />
        public async Task<ReplayResult> ReplayAsync<T>(
            ReplayRequest                                      request,
            Func<ReceivedEvent<T>, CancellationToken, Task>   handler,
            CancellationToken                                 ct = default)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));
            if (handler  is null) throw new ArgumentNullException(nameof(handler));

            var startedAt = DateTimeOffset.UtcNow;
            int  replayed   = 0;
            int  skipped    = 0;
            long lastOffset = -1L;

            // ── 1. Reposition consumer group offset if requested ──────────────
            if (_adminClient != null)
            {
                long? specificOffset = request.StartOffset;

                if (specificOffset == null && request.StartTimestamp.HasValue)
                {
                    var tsResults = await _adminClient.ListOffsetsForTimestampAsync(
                        new ListOffsetsRequest
                        {
                            Topic     = request.Topic,
                            Timestamp = request.StartTimestamp.Value
                        }, ct).ConfigureAwait(false);

                    specificOffset = tsResults.Count > 0 ? tsResults[0].CommittedOffset : null;
                }

                if (specificOffset.HasValue)
                {
                    await _adminClient.ResetOffsetsAsync(new ResetOffsetsRequest
                    {
                        ConsumerGroupId = request.ReplayConsumerGroup,
                        Topic           = request.Topic,
                        Target          = OffsetResetTarget.SpecificOffset,
                        SpecificOffset  = specificOffset.Value
                    }, ct).ConfigureAwait(false);
                }
                else
                {
                    // No positioning hint → start from the earliest available offset.
                    await _adminClient.ResetOffsetsAsync(new ResetOffsetsRequest
                    {
                        ConsumerGroupId = request.ReplayConsumerGroup,
                        Topic           = request.Topic,
                        Target          = OffsetResetTarget.Earliest
                    }, ct).ConfigureAwait(false);
                }
            }

            // ── 2. Determine high-watermark for the stop condition ────────────
            long highWatermark = await GetHighWatermarkAsync(request.Topic, request.ReplayConsumerGroup, ct)
                                      .ConfigureAwait(false);

            // ── 3. Subscribe and deliver events ──────────────────────────────
            var subscribeReq = StreamConsumePrimitives.CreateSubscribeRequest(
                request.Topic,
                request.ReplayConsumerGroup,
                autoCommit: false);

            HashSet<string>? excluded = request.ExcludedEventTypes?.Count > 0
                ? new HashSet<string>(request.ExcludedEventTypes, StringComparer.OrdinalIgnoreCase)
                : null;

            DateTime? previousEventTime = null;

            await foreach (var msg in _broker.SubscribeAsync(subscribeReq, ct).ConfigureAwait(false))
            {
                lastOffset = msg.Offset;

                // Stop at end-offset or high-watermark (end of log).
                if (request.EndOffset.HasValue && msg.Offset > request.EndOffset.Value) break;
                if (highWatermark >= 0 && msg.Offset >= highWatermark) break;

                // Stop after receiving the requested number of messages.
                if (request.MaxMessages.HasValue && replayed >= request.MaxMessages.Value) break;

                // ── Filter ────────────────────────────────────────────────
                string? evtType = null;
                msg.Headers?.TryGetValue(StreamHeaderNames.EventType, out evtType);
                if (excluded != null && evtType != null && excluded.Contains(evtType))
                {
                    skipped++;
                    continue;
                }

                // ── Deserialize payload ───────────────────────────────────
                T? payload = default;
                if (msg.PayloadBytes is { Length: > 0 })
                {
                    try   { payload = _serializer.Deserialize<T>(msg.PayloadBytes); }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(
                            ex,
                            "Replay skipped malformed payload for topic {Topic} offset {Offset} event {EventId}.",
                            msg.Topic,
                            msg.Offset,
                            msg.EventId);
                        skipped++;
                        continue;
                    }
                }

                // ── Re-hydrate envelope from broker headers ────────────────
                var envelope = StreamEnvelopeFactory.Create(msg, payload, evtType);

                // ── Speed throttling ──────────────────────────────────────
                if (request.SpeedMode != ReplaySpeedMode.Maximum && previousEventTime.HasValue)
                {
                    var gap = envelope.OccurredAt - previousEventTime.Value;
                    if (gap > TimeSpan.Zero)
                    {
                        double factor = request.SpeedMode == ReplaySpeedMode.Throttled
                            ? Math.Max(0.001, request.SpeedFactor)
                            : 1.0; // Realtime
                        var delay = TimeSpan.FromTicks((long)(gap.Ticks / factor));
                        // Cap at 60 s to avoid runaway delay on sparse topics.
                        if (delay > TimeSpan.Zero && delay <= TimeSpan.FromSeconds(60))
                            await Task.Delay(delay, ct).ConfigureAwait(false);
                    }
                }
                previousEventTime = envelope.OccurredAt;

                // ── Build ReceivedEvent<T> ────────────────────────────────
                var receivedEvent = StreamConsumePrimitives.CreateReceivedEvent(
                    envelope,
                    BrokerAckContext.FromMessage(_broker, msg),
                    msg.Topic,
                    msg.Partition,
                    msg.Offset);

                await handler(receivedEvent, ct).ConfigureAwait(false);

                if (request.CommitOnReplay)
                {
                    await _broker.AckAsync(new BrokerAckRequest
                    {
                        Topic     = msg.Topic,
                        Partition = msg.Partition,
                        Offset    = msg.Offset,
                        AckHandle = msg.AckHandle
                    }, ct).ConfigureAwait(false);
                }

                replayed++;
            }

            return new ReplayResult
            {
                MessagesReplayed = replayed,
                MessagesSkipped  = skipped,
                StartedAt        = startedAt,
                CompletedAt      = DateTimeOffset.UtcNow,
                FinalOffset      = lastOffset
            };
        }

        /// <inheritdoc />
        public async Task<long> EstimateReplayCountAsync(
            ReplayRequest     request,
            CancellationToken ct = default)
        {
            if (_adminClient is null) return -1;

            long startOff = request.StartOffset ?? 0;

            if (startOff == 0 && request.StartTimestamp.HasValue)
            {
                try
                {
                    var tsResults = await _adminClient.ListOffsetsForTimestampAsync(
                        new ListOffsetsRequest
                        {
                            Topic     = request.Topic,
                            Timestamp = request.StartTimestamp.Value
                        }, ct).ConfigureAwait(false);

                    if (tsResults.Count > 0)
                        startOff = tsResults[0].CommittedOffset;
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(
                        ex,
                        "Replay estimate failed while resolving start offset for topic {Topic} at timestamp {StartTimestamp}.",
                        request.Topic,
                        request.StartTimestamp);
                    return -1;
                }
            }

            long hwm = await GetHighWatermarkAsync(request.Topic, request.ReplayConsumerGroup, ct)
                            .ConfigureAwait(false);
            if (hwm < 0) return -1;

            long endOff = request.EndOffset.HasValue
                ? Math.Min(request.EndOffset.Value, hwm)
                : hwm;

            long estimate = Math.Max(0, endOff - startOff);

            return request.MaxMessages.HasValue
                ? Math.Min(estimate, request.MaxMessages.Value)
                : estimate;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private async Task<long> GetHighWatermarkAsync(
            string topicName, string groupId, CancellationToken ct)
        {
            if (_adminClient is null) return -1;
            try
            {
                var results = await _adminClient.GetCommittedOffsetsAsync(groupId, topicName, ct)
                                               .ConfigureAwait(false);
                return results.Count > 0 ? results.Max(r => r.HighWatermark) : -1;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(
                    ex,
                    "Replay high-watermark lookup failed for topic {Topic} consumer group {ConsumerGroupId}.",
                    topicName,
                    groupId);
                return -1;
            }
        }
    }
}
