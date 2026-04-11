using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Scheduling;

// ── Scheduler Interface ───────────────────────────────────────────────────────

/// <summary>
/// Schedules streaming events for deferred or time-delayed delivery.
/// <para>
/// Messages can be scheduled at an absolute <see cref="DateTimeOffset"/> via
/// <see cref="ScheduleAsync{TPayload}"/>, or after a relative <see cref="TimeSpan"/> via
/// <see cref="DelayAsync{TPayload}"/>. The background delivery loop is managed via
/// <see cref="StartAsync"/> and <see cref="StopAsync"/>.
/// </para>
/// </summary>
public interface IMessageScheduler : IAsyncDisposable
{
    /// <summary>Schedule a message for delivery at an absolute time.</summary>
    Task<string> ScheduleAsync<TPayload>(
        string topic,
        EventEnvelope<TPayload> envelope,
        DateTimeOffset deliverAt,
        CancellationToken ct = default);

    /// <summary>Schedule a message for delivery after a relative delay.</summary>
    Task<string> DelayAsync<TPayload>(
        string topic,
        EventEnvelope<TPayload> envelope,
        TimeSpan delay,
        CancellationToken ct = default);

    /// <summary>Cancel a pending scheduled message.</summary>
    Task<bool> CancelAsync(string scheduleId, CancellationToken ct = default);

    /// <summary>Retrieve info about a scheduled message.</summary>
    Task<ScheduledMessage> GetAsync(string scheduleId, CancellationToken ct = default);

    /// <summary>List all pending messages for a topic.</summary>
    Task<IReadOnlyList<ScheduledMessage>> ListPendingAsync(string topic, CancellationToken ct = default);

    /// <summary>Start the background delivery loop.</summary>
    Task StartAsync(CancellationToken ct = default);

    /// <summary>Stop the background delivery loop.</summary>
    Task StopAsync(CancellationToken ct = default);
}

// ── Models ────────────────────────────────────────────────────────────────────

public sealed class ScheduledMessage
{
    public string                 ScheduleId  { get; set; }
    public string                 Topic       { get; set; }
    public byte[]                 PayloadBytes { get; set; }
    public string                 ContentType { get; set; }
    public DateTimeOffset         DeliverAt   { get; set; }
    public DateTimeOffset         CreatedAt   { get; set; }
    public ScheduledMessageStatus Status      { get; set; }
    public string                 PartitionKey { get; set; }
    public string                 EventId     { get; set; }
    public Dictionary<string, string> Headers { get; set; } = new();
}

public enum ScheduledMessageStatus
{
    Pending,
    Delivered,
    Cancelled,
    Failed
}
