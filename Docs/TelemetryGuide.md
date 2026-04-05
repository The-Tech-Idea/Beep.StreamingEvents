# Beep Streaming — Telemetry Guide

## Overview

Beep Streaming includes built-in OpenTelemetry-compatible instrumentation using only standard .NET APIs:
- `System.Diagnostics.ActivitySource` for distributed tracing
- `System.Diagnostics.Metrics.Meter` for metrics (counters, histograms, observable gauges)

No external NuGet packages are required. The instrumentation is opt-in — enable it in your OTel builder.

---

## 1. Enabling Telemetry

### In the Coordinator

```csharp
// Register consumer lag monitor (optional)
EventStreamingCoordinator.EnableTelemetry(lagMonitor);

// Or without lag monitoring:
EventStreamingCoordinator.EnableTelemetry();
```

### In Your OTel Builder

```csharp
builder.WithTracing(tracing =>
    tracing.AddSource("TheTechIdea.Beep.Streaming"));

builder.WithMetrics(metrics =>
    metrics.AddMeter("beep.streaming"));
```

---

## 2. Identifiers

| Property | Value |
|----------|-------|
| `ActivitySourceName` | `TheTechIdea.Beep.Streaming` |
| `MeterName` | `beep.streaming` |
| `Version` | `1.0.0` |

---

## 3. Available Metrics

### Counters

| Metric | Unit | Description |
|--------|------|-------------|
| `beep.streaming.messages.published` | messages | Successfully published |
| `beep.streaming.messages.consumed` | messages | Successfully consumed and handled |
| `beep.streaming.messages.failed` | messages | Failed delivery or processing |
| `beep.streaming.messages.dead_lettered` | messages | Sent to DLQ |
| `beep.streaming.messages.retried` | messages | Retry attempts |
| `beep.streaming.messages.duplicate` | messages | Duplicates rejected (idempotency) |
| `beep.streaming.circuit_breaker.tripped` | events | Circuit breaker open transitions |
| `beep.streaming.schema.validation_failed` | messages | Schema validation failures |

### Histograms

| Metric | Unit | Description |
|--------|------|-------------|
| `beep.streaming.handler.duration` | ms | Consumer handler execution time |
| `beep.streaming.publish.latency` | ms | Broker publish round-trip latency |
| `beep.streaming.end_to_end.latency` | ms | Producer timestamp → consumer handler start |

### Observable Gauges

| Metric | Unit | Description |
|--------|------|-------------|
| `beep.streaming.consumer.lag` | messages | Total unconsumed message count |

---

## 4. Distributed Tracing

Use the shared `ActivitySource` for publish and consume spans:

### Producer Span

```csharp
using var activity = StreamTelemetryInstrumentation.Source.StartActivity(
    "publish-order", ActivityKind.Producer);

activity?.SetTag("messaging.system", "beep");
activity?.SetTag("messaging.destination", "orders.order.placed.v1");

await coordinator.PublishAsync(envelope, ct);

StreamTelemetryInstrumentation.MessagesPublished.Add(1,
    new KeyValuePair<string, object?>("topic", "orders.order.placed.v1"));
```

### Consumer Span

```csharp
using var activity = StreamTelemetryInstrumentation.Source.StartActivity(
    "consume-order", ActivityKind.Consumer);

var sw = Stopwatch.StartNew();
await ProcessMessageAsync(message, ct);
sw.Stop();

StreamTelemetryInstrumentation.HandlerDuration.Record(sw.Elapsed.TotalMilliseconds,
    new KeyValuePair<string, object?>("topic", topic));
StreamTelemetryInstrumentation.MessagesConsumed.Add(1,
    new KeyValuePair<string, object?>("topic", topic));
```

---

## 5. Consumer Lag Monitoring

Register an `IConsumerLagMonitor` to back the observable gauge:

```csharp
// InMemory implementation available
EventStreamingCoordinator.EnableTelemetry(lagMonitor);
```

The OTel SDK calls the gauge observer on its collection cycle to snapshot current lag.

---

## 6. Local Development (No OTel SDK)

Use `MeterListener` to capture metrics locally:

```csharp
using var listener = new MeterListener();
listener.InstrumentPublished = (instrument, meterListener) =>
{
    if (instrument.Meter.Name == "beep.streaming")
        meterListener.EnableMeasurementEvents(instrument);
};
listener.SetMeasurementEventCallback<long>((instrument, value, tags, state) =>
    Console.WriteLine($"{instrument.Name} = {value}"));
listener.Start();
```

---

## 7. Tags/Dimensions

Recommended tags for all metrics:

| Tag | Description |
|-----|-------------|
| `topic` | Topic name |
| `consumer_group` | Consumer group ID |
| `reason` | Failure reason (for failed metrics) |

---

## 8. Related Examples

- `TelemetryExample.cs` — Full telemetry demo with counters, histograms, and MeterListener

## 9. Related Documentation

- [InterceptorsGuide.md](InterceptorsGuide.md) — W3C trace context propagation
- [PipelineGuide.md](PipelineGuide.md) — Consumer pipeline metrics
