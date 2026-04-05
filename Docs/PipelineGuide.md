---
help_file: pipeline.html
---

# Beep Streaming — Pipeline & Consumer Guide

## Overview

The pipeline subsystem provides production-grade consumer infrastructure: worker pools, backpressure control, retry routing, outbox for reliable publish, and the `ManagedConsumer<T>` that ties them together.

---

## 1. ManagedConsumer

`ManagedConsumer<T>` is the recommended way to consume events. It integrates:

- **ConsumerWorkerPool** — parallel handler execution
- **BackpressureController** — throttles consumption when workers saturate
- **RetryTopicRouter** — routes failed messages to retry/DLQ topics

### Quick Start

```csharp
var consumer = coordinator.CreateManagedConsumer<OrderEvent>(
        "orders.order.placed.v1", "order-processor")
    .WithWorkerPool(concurrency: 4, queueCapacity: 1024)
    .WithBackpressure(highWatermark: 800, lowWatermark: 400)
    .WithRetryRouter(new RetryTopicConfig
    {
        OriginalTopic = "orders.order.placed.v1",
        Levels = new[]
        {
            new RetryTopicLevel { SuffixName = ".retry-1", Delay = TimeSpan.FromSeconds(5), MaxAttempts = 3 },
            new RetryTopicLevel { SuffixName = ".retry-2", Delay = TimeSpan.FromSeconds(30), MaxAttempts = 2 }
        },
        DlqTopicName = "orders.order.placed.v1.dlq"
    })
    .WithHandler(async (received, ct) =>
    {
        // Process the event
        await ProcessOrderAsync(received.Envelope.Payload, ct);
    })
    .Build();

consumer.Start(cancellationToken);
```

### Lifecycle

| Method | Description |
|--------|-------------|
| `Start(CancellationToken)` | Begin consuming and processing |
| `StopAsync()` | Graceful shutdown (drain in-flight) |
| `Dispose()` | Stop + release resources |

---

## 2. ConsumerWorkerPool

The worker pool dispatches events to handler delegates across multiple concurrent workers:

```csharp
// Standalone usage (without ManagedConsumer)
var pool = new ConsumerWorkerPool<OrderEvent>(
    handler: async (evt, ct) => await ProcessAsync(evt, ct),
    concurrency: 4,
    queueCapacity: 1024);
```

- **concurrency**: Number of parallel workers
- **queueCapacity**: Bounded channel capacity (backpressure boundary)

---

## 3. BackpressureController

Controls the rate at which events are pulled from the broker:

```csharp
var backpressure = new BackpressureController(
    highWatermark: 800,   // Pause consumption when queue reaches 800
    lowWatermark: 400);   // Resume consumption when queue drops to 400
```

When the worker pool's queue hits `highWatermark`, the controller signals the consumer to pause fetching. Consumption resumes when the queue drains to `lowWatermark`.

---

## 4. Retry Routing

Failed messages are routed through configurable retry levels before landing in the dead-letter queue:

```
Original → Retry-1 (5s delay, 3 attempts) → Retry-2 (30s delay, 2 attempts) → DLQ
```

```csharp
var retryConfig = new RetryTopicConfig
{
    OriginalTopic = "orders.order.placed.v1",
    Levels = new[]
    {
        new RetryTopicLevel { SuffixName = ".retry-1", Delay = TimeSpan.FromSeconds(5), MaxAttempts = 3 },
        new RetryTopicLevel { SuffixName = ".retry-2", Delay = TimeSpan.FromSeconds(30), MaxAttempts = 2 }
    },
    DlqTopicName = "orders.order.placed.v1.dlq"
};
```

---

## 5. Outbox Pattern

The outbox ensures reliable event publishing — events are first written to a local store, then dispatched to the broker asynchronously:

```csharp
var outboxStore = new InMemoryOutboxStore();
coordinator.EnableOutbox(outboxStore, pollInterval: TimeSpan.FromSeconds(5), batchSize: 50);
```

### Flow

1. Application writes event to outbox store (within local transaction)
2. `OutboxDispatcherService` polls the store every `pollInterval`
3. Pending records are batched and published to the broker
4. Successfully published records are marked as dispatched

### Why Outbox?

- **Exactly-once semantics**: Event is published if and only if the local transaction commits
- **Crash resilience**: Pending events are retried after restart
- **Decoupling**: Publishing doesn't block the business transaction

---

## 6. Stream Processor Pipeline

Build multi-stage processing pipelines with filter → transform → materialize:

```csharp
var pipeline = StreamProcessorPipeline.Create<InputEvent>()
    .UseFilter(evt => evt.Payload.Amount > 100)
    .UseProcessor<OutputEvent>(evt => new OutputEvent(...))
    .UseMaterializedView(events => UpdateDashboard(events))
    .Build();
```

---

## 7. Compacted Topics

Compacted topics retain only the latest value per key — useful for snapshots and configuration:

```csharp
var descriptor = new TopicDescriptor
{
    TopicName = "config.app.settings.v1",
    IsCompacted = true,
    IsTombstoneAllowed = true,
    RetentionPolicy = "compact"
};
```

---

## 8. Related Examples

- `ManagedConsumerExample.cs` — Full managed consumer with builder
- `OutboxPatternExample.cs` — Outbox pattern demo
- `StreamProcessorPipelineExample.cs` — Multi-stage pipeline
- `CompactedTopicExample.cs` — Compacted topic snapshots

## 9. Related Documentation

- [InterceptorsGuide.md](InterceptorsGuide.md) — Interceptor pipeline
- [ReactiveStreaming.md](ReactiveStreaming.md) — Reactive operators
- [ConfigurationReference.md](ConfigurationReference.md) — Config properties
