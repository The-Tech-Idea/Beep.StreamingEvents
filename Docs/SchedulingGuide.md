---
help_file: scheduling.html
---

# Beep Streaming — Scheduling Guide

> Authoritative source for `MessageSchedulerService` — WAL semantics,
> delivery tick loop, message status states, and the SCHED-1 fix.

---

## 1. Overview

`MessageSchedulerService` (in `Scheduling/`) provides **time-deferred message delivery**.
Producers schedule a message to be delivered to a topic at a future
`DateTimeOffset`, or after a relative `TimeSpan` delay.

Scheduled messages are **durability-backed**: the service persists them to an
internal topic named `__scheduled_{targetTopic}` before returning a schedule ID.
If the process restarts, the delivery loop replays the WAL topic to recover all
pending entries.

---

## 2. IMessageScheduler Interface

```csharp
public interface IMessageScheduler
{
    /// Schedule delivery at an absolute UTC instant.
    Task<string> ScheduleAsync<TPayload>(
        string topic, EventEnvelope<TPayload> envelope,
        DateTimeOffset deliverAt, CancellationToken ct = default);

    /// Schedule delivery after a relative delay.
    Task<string> DelayAsync<TPayload>(
        string topic, EventEnvelope<TPayload> envelope,
        TimeSpan delay, CancellationToken ct = default);

    /// Cancel a pending schedule. Returns false if already delivered or unknown.
    Task<bool> CancelAsync(string scheduleId, CancellationToken ct = default);

    /// Retrieve a specific scheduled message by its ID.
    Task<ScheduledMessage> GetAsync(string scheduleId, CancellationToken ct = default);

    /// List all pending messages for a given topic, ordered by DeliverAt.
    Task<IReadOnlyList<ScheduledMessage>> ListPendingAsync(string topic, CancellationToken ct = default);

    Task StartAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
}
```

---

## 3. ScheduledMessage Status States

| Status | Description |
|--------|-------------|
| `Pending` | Accepted, not yet delivered |
| `Delivered` | Successfully published to the target topic |
| `Failed` | Delivery failed after all retries; check `ErrorMessage` |
| `Cancelled` | Cancelled by caller before delivery |

---

## 4. WAL Semantics

The scheduler persists each `ScheduledMessage` to the topic `__scheduled_{topic}`:

```
Physical topic: __scheduled_orders
                ├── offset 0: Pending  ScheduleId=a1  DeliverAt=t+5min
                ├── offset 1: Pending  ScheduleId=a2  DeliverAt=t+10min
                ├── offset 2: Delivered ScheduleId=a1 (tombstone  — SCHED-1 fix)
                └── offset 3: Pending  ScheduleId=a3  DeliverAt=t+15min
```

**SCHED-1 fix**: Previously, delivered and failed status changes were only made
in memory. After restart the scheduler would re-deliver already-delivered
messages. The fix: `UpdateStatusAsync` **appends a tombstone record** (same
`ScheduleId`, updated `Status`) to the WAL topic after every state change.
On startup, the recovery loop replays the WAL and uses the last-seen status
record per `ScheduleId` to rebuild the in-memory `_pending` dictionary.

---

## 5. Delivery Tick Loop

The scheduler runs a background `DeliveryLoopAsync` that fires every 100 ms
(configurable via constructor `tickInterval`):

```
while not cancelled:
   now = DateTimeOffset.UtcNow
   for each msg in _pending where msg.Status == Pending AND msg.DeliverAt <= now:
       try:
           publishes msg to target topic via _broker.PublishAsync(...)
           UpdateStatusAsync(msg, Delivered)   // appends tombstone to WAL (SCHED-1)
       catch:
           UpdateStatusAsync(msg, Failed, errorMessage)  // appends tombstone to WAL
   sleep tickInterval
```

---

## 6. Usage

```csharp
// Inject the scheduler
var scheduler = host.Services.GetRequiredService<IMessageScheduler>();
await scheduler.StartAsync(appCt);

// Schedule 5 minutes from now
string id = await scheduler.ScheduleAsync(
    topic: "orders",
    envelope: new EventEnvelope<OrderPlaced>
    {
        EventType    = "ecommerce.order.OrderPlaced",
        Topic        = "orders",
        PartitionKey = "customer-42",
        Payload      = new OrderPlaced("ORD-001", "customer-42", 99.95m, DateTime.UtcNow)
    },
    deliverAt: DateTimeOffset.UtcNow.AddMinutes(5));

Console.WriteLine($"Scheduled as {id}");

// Check status
var msg = await scheduler.GetAsync(id);
Console.WriteLine(msg.Status); // Pending | Delivered | Failed | Cancelled

// Cancel before delivery
bool cancelled = await scheduler.CancelAsync(id);
```

---

## 7. ScheduledMessage Properties

| Property | Type | Description |
|----------|------|-------------|
| `ScheduleId` | string | Unique GUID assigned at schedule time |
| `Topic` | string | Target topic for delivery |
| `PayloadBytes` | byte[] | Serialized payload |
| `ContentType` | string | MIME type (from `IEventSerializer`) |
| `DeliverAt` | DateTimeOffset | Scheduled delivery time |
| `CreatedAt` | DateTimeOffset | Time the schedule was created |
| `Status` | ScheduledMessageStatus | Current state |
| `PartitionKey` | string? | Forwarded from source `EventEnvelope` |
| `EventId` | string? | Forwarded from source `EventEnvelope` |
| `Headers` | Dictionary | Forwarded envelope headers |
| `ErrorMessage` | string? | Populated on `Failed` status |

---

## 8. Configuration

```properties
# In appsettings.json or .properties
scheduling.tick.interval.ms=100
scheduling.internal.topic.prefix=__scheduled_
```
