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
/// <para><b>R3-P5-01 P-31/P-32 — recovery gap:</b> On restart all pending messages
/// are lost. The persisted records in the <c>__scheduled_</c> broker topic are
/// <em>not</em> re-hydrated into <c>_pending</c> on startup. Callers that require
/// durable scheduling must implement a recovery path that reads the schedule topic
/// and re-populates the in-memory store (tracked as R3-P5-01 G-1).</para>
/// <para><b>R3-P5-04 G-4 — durable status update:</b> Delivery status
/// (<c>Delivered</c>/<c>Failed</c>) is updated in memory only. The persisted record
/// in the schedule topic retains <c>Pending</c> status, so WAL replay would see all
/// messages as undelivered.</para>
/// </remarks>
public sealed class MessageSchedulerService : IMessageScheduler
{
    private readonly IBrokerAdapter   _broker;
    private readonly IEventSerializer _serializer;
    private readonly ConcurrentDictionary<string, ScheduledMessage> _pending = new();
    private readonly TimeSpan _tickInterval;

    private CancellationTokenSource _loopCts;
    private Task                    _loopTask;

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

        // Persist to internal topic for durability
        await PersistAsync(msg, ct).ConfigureAwait(false);

        return msg.ScheduleId;
    }

    public Task<string> DelayAsync<TPayload>(
        string topic, EventEnvelope<TPayload> envelope, TimeSpan delay, CancellationToken ct = default)
    {
        return ScheduleAsync(topic, envelope, DateTimeOffset.UtcNow + delay, ct);
    }

    public Task<bool> CancelAsync(string scheduleId, CancellationToken ct = default)
    {
        if (_pending.TryGetValue(scheduleId, out var msg) && msg.Status == ScheduledMessageStatus.Pending)
        {
            msg.Status = ScheduledMessageStatus.Cancelled;
            return Task.FromResult(true);
        }
        return Task.FromResult(false);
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
                    ["x-schedule-status"] = msg.Status.ToString(),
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
