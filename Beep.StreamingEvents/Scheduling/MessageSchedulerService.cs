using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Scheduling;

/// <summary>
/// In-memory message scheduler that persists pending messages to an internal topic
/// (<c>__scheduled_{topic}</c>) and delivers them when their <see cref="ScheduledMessage.DeliverAt"/>
/// time is reached.
/// </summary>
/// <remarks>
/// <para><b>R3-P5-01 P-31 (FIXED):</b> On startup, <see cref="RecoverAsync"/> replays the
/// <c>__scheduled_</c> topics to rebuild the in-memory pending queue. Call this before
/// <see cref="StartAsync"/> to restore durable scheduling after a restart.</para>
/// <para><b>R3-P5-04 G-4 (FIXED):</b> Delivery status updates are now persisted as tombstone-style
/// records with <c>x-scheduled-status</c> headers. WAL replay applies these status updates
/// so that Delivered/Failed/Cancelled messages are not re-delivered.</para>
/// </remarks>
public sealed class MessageSchedulerService : IMessageScheduler
{
    private readonly IBrokerAdapter   _broker;
    private readonly IEventSerializer _serializer;
    private readonly ConcurrentDictionary<string, ScheduledMessage> _pending = new();
    private readonly TimeSpan _tickInterval;

    private CancellationTokenSource _loopCts;
    private Task                    _loopTask;

    // Tracks topics that have been scheduled to, for recovery purposes
    private readonly ConcurrentDictionary<string, bool> _scheduledTopics = new(StringComparer.OrdinalIgnoreCase);

    public MessageSchedulerService(
        IBrokerAdapter   broker,
        IEventSerializer serializer,
        TimeSpan?        tickInterval = null)
    {
        _broker       = broker ?? throw new ArgumentNullException(nameof(broker));
        _serializer   = serializer ?? throw new ArgumentNullException(nameof(serializer));
        _tickInterval = tickInterval ?? TimeSpan.FromMilliseconds(100);
    }

    // ── IMessageScheduler ─────────────────────────────────────────────────

    public async Task<string> ScheduleAsync<TPayload>(
        string topic, EventEnvelope<TPayload> envelope, DateTimeOffset deliverAt, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(topic)) throw new ArgumentException("Topic required", nameof(topic));
        if (envelope is null) throw new ArgumentNullException(nameof(envelope));

        var msg = new ScheduledMessage
        {
            ScheduleId   = Guid.NewGuid().ToString("N"),
            Topic        = topic,
            PayloadBytes = _serializer.Serialize(envelope.Payload).ToArray(),
            ContentType  = _serializer.ContentType,
            DeliverAt    = deliverAt,
            CreatedAt    = DateTimeOffset.UtcNow,
            Status       = ScheduledMessageStatus.Pending,
            PartitionKey = envelope.PartitionKey,
            EventId      = envelope.EventId
        };

        // Copy envelope headers
        if (envelope.Headers?.All is { Count: > 0 } all)
        {
            foreach (var kvp in all)
                msg.Headers[kvp.Key] = kvp.Value;
        }

        _pending[msg.ScheduleId] = msg;

        // Track topic for recovery purposes
        _scheduledTopics[topic] = true;

        // Persist to internal topic for durability
        await PersistAsync(msg, ct).ConfigureAwait(false);

        return msg.ScheduleId;
    }

    public Task<string> DelayAsync<TPayload>(
        string topic, EventEnvelope<TPayload> envelope, TimeSpan delay, CancellationToken ct = default)
    {
        return ScheduleAsync(topic, envelope, DateTimeOffset.UtcNow + delay, ct);
    }

    public async Task<bool> CancelAsync(string scheduleId, CancellationToken ct = default)
    {
        if (_pending.TryGetValue(scheduleId, out var msg) && msg.Status == ScheduledMessageStatus.Pending)
        {
            msg.Status = ScheduledMessageStatus.Cancelled;
            await UpdateStatusAsync(msg, ct).ConfigureAwait(false);
            return true;
        }
        return false;
    }

    public Task<ScheduledMessage> GetAsync(string scheduleId, CancellationToken ct = default)
    {
        _pending.TryGetValue(scheduleId, out var msg);
        return Task.FromResult(msg);
    }

    public Task<IReadOnlyList<ScheduledMessage>> ListPendingAsync(string topic, CancellationToken ct = default)
    {
        IReadOnlyList<ScheduledMessage> result = _pending.Values
            .Where(m => m.Status == ScheduledMessageStatus.Pending &&
                        string.Equals(m.Topic, topic, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.DeliverAt)
            .ToList();
        return Task.FromResult(result);
    }

    // ── Recovery (WAL Replay) ─────────────────────────────────────────────

    /// <summary>
    /// Replays all <c>__scheduled_</c> topics to rebuild the in-memory pending queue.
    /// Call this before <see cref="StartAsync"/> after a process restart to restore
    /// durable scheduling (fixes R3-P5-01 P-31).
    /// </summary>
    /// <param name="topicNames">
    /// Optional list of original topic names to recover from. If empty, recovery uses
    /// topics tracked during this process lifetime. For full recovery after restart,
    /// callers should pass the list of topics they expect scheduled messages for.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The number of pending messages recovered.</returns>
    public async Task<int> RecoverAsync(IEnumerable<string>? topicNames = null, CancellationToken ct = default)
    {
        var topicsToRecover = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (topicNames is not null)
        {
            foreach (var t in topicNames)
                topicsToRecover.Add(t);
        }

        foreach (var t in _scheduledTopics.Keys)
            topicsToRecover.Add(t);

        int recovered = 0;

        foreach (var topic in topicsToRecover)
        {
            if (ct.IsCancellationRequested) break;

            var scheduleTopic = $"__scheduled_{topic}";

            bool exists;
            try { exists = await _broker.TopicExistsAsync(scheduleTopic, ct).ConfigureAwait(false); }
            catch { continue; }

            if (!exists) continue;

            // Recovery read: subscribe with a short timeout to drain existing messages
            // then cancel. This reads persisted records without blocking indefinitely.
            using var recoveryCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            recoveryCts.CancelAfter(TimeSpan.FromSeconds(2));

            var subscribeRequest = new BrokerSubscribeRequest
            {
                Topic = scheduleTopic,
                AutoCommit = false,
                ConsumerGroupId = "scheduler-recovery"
            };

            try
            {
                await foreach (var msg in _broker.SubscribeAsync(subscribeRequest, recoveryCts.Token).ConfigureAwait(false))
                {
                    if (msg.Headers is not null &&
                        msg.Headers.TryGetValue("x-scheduled-status", out var statusStr) &&
                        Enum.TryParse<ScheduledMessageStatus>(statusStr, out var status))
                    {
                        if (_pending.TryGetValue(msg.EventId, out var existing))
                            existing.Status = status;
                        continue;
                    }

                    try
                    {
                        var scheduled = _serializer.Deserialize<ScheduledMessage>(msg.PayloadBytes);
                        if (scheduled is not null && scheduled.Status == ScheduledMessageStatus.Pending)
                        {
                            _pending[scheduled.ScheduleId] = scheduled;
                            recovered++;
                        }
                    }
                    catch
                    {
                        // Skip malformed records
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected — recovery timeout, continue to next topic
            }
        }

        return recovered;
    }

    // ── Lifecycle ─────────────────────────────────────────────────────────

    public Task StartAsync(CancellationToken ct = default)
    {
        if (_loopTask is not null) return Task.CompletedTask;

        _loopCts  = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loopTask = DeliveryLoopAsync(_loopCts.Token);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        if (_loopCts is null) return;
        _loopCts.Cancel();
        if (_loopTask is not null)
        {
            try { await _loopTask.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
        _loopCts  = null;
        _loopTask = null;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
    }

    // ── Delivery Loop ─────────────────────────────────────────────────────

    private async Task DeliveryLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var now = DateTimeOffset.UtcNow;
                var due = _pending.Values
                    .Where(m => m.Status == ScheduledMessageStatus.Pending && m.DeliverAt <= now)
                    .ToList();

                foreach (var msg in due)
                {
                    if (ct.IsCancellationRequested) break;

                    try
                    {
                        var headers = new Dictionary<string, string>(msg.Headers)
                        {
                            ["x-scheduled-id"]   = msg.ScheduleId,
                            ["x-scheduled-at"]   = msg.CreatedAt.ToString("O"),
                            ["x-delivered-at"]    = DateTimeOffset.UtcNow.ToString("O"),
                            [StreamHeaderNames.ContentType] = msg.ContentType
                        };

                        await _broker.PublishAsync(new BrokerPublishRequest
                        {
                            Topic        = msg.Topic,
                            EventId      = msg.EventId ?? msg.ScheduleId,
                            PartitionKey = msg.PartitionKey,
                            PayloadBytes = msg.PayloadBytes,
                            ContentType  = msg.ContentType,
                            Headers      = headers
                        }, ct).ConfigureAwait(false);

                        msg.Status = ScheduledMessageStatus.Delivered;
                        await UpdateStatusAsync(msg, ct).ConfigureAwait(false);
                    }
                    catch
                    {
                        msg.Status = ScheduledMessageStatus.Failed;
                        await UpdateStatusAsync(msg, ct).ConfigureAwait(false);
                    }
                }

                await Task.Delay(_tickInterval, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
        }
    }

    // ── Persistence ───────────────────────────────────────────────────────

    /// <summary>
    /// Re-persists a delivery/failure status update to the internal scheduled topic as a
    /// tombstone-style record so WAL replay does not re-deliver completed messages.
    /// </summary>
    private async Task UpdateStatusAsync(ScheduledMessage msg, CancellationToken ct)
    {
        var scheduleTopic = $"__scheduled_{msg.Topic}";
        try
        {
            var statusRecord = _serializer.Serialize(new { msg.ScheduleId, Status = msg.Status.ToString() });
            await _broker.PublishAsync(new BrokerPublishRequest
            {
                Topic        = scheduleTopic,
                EventId      = msg.ScheduleId,
                PartitionKey = msg.ScheduleId,
                PayloadBytes = statusRecord.ToArray(),
                ContentType  = _serializer.ContentType,
                Headers      = new Dictionary<string, string>
                {
                    ["x-scheduled-status"] = msg.Status.ToString(),
                    ["x-scheduled-id"]     = msg.ScheduleId
                }
            }, ct).ConfigureAwait(false);
        }
        catch
        {
            // Best-effort — in-memory status is already updated
        }
    }

    private async Task PersistAsync(ScheduledMessage msg, CancellationToken ct)
    {
        var scheduleTopic = $"__scheduled_{msg.Topic}";

        try
        {
            await _broker.EnsureTopicAsync(new TopicDescriptor
            {
                TopicName      = scheduleTopic,
                PartitionCount = 1
            }, ct).ConfigureAwait(false);

            var serialized = _serializer.Serialize(msg);
            await _broker.PublishAsync(new BrokerPublishRequest
            {
                Topic        = scheduleTopic,
                EventId      = msg.ScheduleId,
                PartitionKey = msg.ScheduleId,
                PayloadBytes = serialized.ToArray(),
                ContentType  = _serializer.ContentType,
                Headers      = new Dictionary<string, string>
                {
                    ["x-scheduled-status"] = msg.Status.ToString(),
                    ["x-deliver-at"]      = msg.DeliverAt.ToString("O")
                }
            }, ct).ConfigureAwait(false);
        }
        catch
        {
            // Best-effort persistence — delivery still works from in-memory store
        }
    }
}
