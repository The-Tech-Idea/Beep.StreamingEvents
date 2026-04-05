---
help_file: replay.html
---

# Beep Streaming — Replay Guide

## Overview

The replay subsystem lets you re-deliver events from a topic to a handler — useful for rebuilding state, debugging, auditing, and testing. Replay sessions do not affect production consumer group offsets by default.

---

## 1. Enabling Replay

```csharp
// Call once before using ReplayAsync
coordinator.EnableReplay();
```

This creates an internal `StreamReplayCoordinator` that uses the coordinator's broker and serializer.

---

## 2. Replay Modes

| Mode | Description |
|------|-------------|
| `Maximum` | As fast as possible — no artificial delay |
| `Throttled` | Events delivered at `SpeedFactor × real-time` |
| `Realtime` | Preserves original inter-event timing |

---

## 3. ReplayRequest Properties

| Property | Type | Description |
|----------|------|-------------|
| `Topic` | string | Topic to replay from |
| `ReplayConsumerGroup` | string | Unique group ID for replay (avoid production groups) |
| `StartOffset` | long? | Absolute offset to start from (highest priority) |
| `StartTimestamp` | DateTimeOffset? | Start from first offset at or after this time |
| `EndOffset` | long? | Stop at this offset (inclusive) |
| `MaxMessages` | int? | Maximum events to replay |
| `ExcludedEventTypes` | IReadOnlyList\<string\> | Event types to skip |
| `SpeedFactor` | double | Multiplier for Throttled mode (1.0 = real-time) |
| `SpeedMode` | ReplaySpeedMode | Delivery rate strategy |
| `CommitOnReplay` | bool | Whether to commit offsets (default: false) |

---

## 4. Examples

### Offset-Based Replay

```csharp
var result = await coordinator.ReplayAsync<OrderEvent>(
    new ReplayRequest
    {
        Topic = "orders.order.placed.v1",
        ReplayConsumerGroup = "replay-audit",
        StartOffset = 0,
        EndOffset = 999,
        SpeedMode = ReplaySpeedMode.Maximum
    },
    handler: async (received, ct) =>
    {
        Console.WriteLine($"Replayed: {received.Envelope.EventType}");
    },
    cancellationToken);

Console.WriteLine($"Replayed {result.MessagesReplayed} messages");
```

### Time-Range Replay

```csharp
var result = await coordinator.ReplayAsync<OrderEvent>(
    new ReplayRequest
    {
        Topic = "orders.order.placed.v1",
        ReplayConsumerGroup = "replay-debug",
        StartTimestamp = DateTimeOffset.UtcNow.AddHours(-2),
        MaxMessages = 100,
        SpeedMode = ReplaySpeedMode.Throttled,
        SpeedFactor = 10.0  // 10× real-time
    },
    handler: async (received, ct) =>
    {
        await RebuildStateAsync(received.Envelope.Payload, ct);
    },
    cancellationToken);
```

### Filtered Replay (Skip Heartbeats)

```csharp
var result = await coordinator.ReplayAsync<SensorReading>(
    new ReplayRequest
    {
        Topic = "iot.sensors.temperature.v1",
        ReplayConsumerGroup = "replay-filtered",
        StartOffset = 0,
        ExcludedEventTypes = new[] { "HeartbeatEvent", "DiagnosticEvent" },
        SpeedMode = ReplaySpeedMode.Maximum
    },
    handler: async (received, ct) => { /* process */ },
    cancellationToken);
```

---

## 5. ReplayResult

After completion, `ReplayAsync` returns:

| Property | Description |
|----------|-------------|
| `MessagesReplayed` | Events delivered to handler |
| `MessagesSkipped` | Events excluded (filtered types) |
| `StartedAt` | When the replay session began |
| `CompletedAt` | When the replay session ended |

---

## 6. Best Practices

- **Always use a unique `ReplayConsumerGroup`** — never reuse production group IDs
- **Keep `CommitOnReplay = false`** unless you intentionally want to advance offsets
- **Use `MaxMessages`** to limit replay scope during debugging
- **Use `ExcludedEventTypes`** to skip noise (heartbeats, diagnostics)
- **Use `Throttled` mode with `SpeedFactor`** for load testing at controlled rates

---

## 7. Related Examples

- `ReplayExample.cs` — All replay modes demonstrated

## 8. Related Documentation

- [StorageProviders.md](StorageProviders.md) — Storage for replay data
- [SagasGuide.md](SagasGuide.md) — Saga orchestration
