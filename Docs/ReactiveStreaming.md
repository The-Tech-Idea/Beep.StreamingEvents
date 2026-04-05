---
help_file: reactive.html
---

# Beep Streaming — Reactive Streaming Guide

## Overview

Beep Streaming provides a reactive programming layer on top of the event streaming infrastructure — without depending on Rx.NET. The built-in `IReactiveEventStream<T>` interface offers familiar LINQ-style operators (Where, Select, Buffer, Throttle, etc.) backed by `IAsyncEnumerable` and `Channel<T>`.

---

## 1. Core Concept

```
Broker → IAsyncEnumerable<ReceivedEvent<T>> → IReactiveEventStream<T> → Operators → IAsyncEnumerable<T>
                                                                                   or IObservable<T>
                                                                                   or ChannelReader<T>
```

All reactive streams are **warm** — they start flowing when you subscribe (iterate). No events are buffered before the first consumer attaches.

---

## 2. Creating a Reactive Stream

### From the Coordinator

```csharp
IReactiveEventStream<ReceivedEvent<OrderEvent>> stream =
    coordinator.AsReactive<OrderEvent>(
        topic: "orders.order.placed.v1",
        consumerGroup: "reactive-processor",
        cancellationToken);
```

### From IAsyncEnumerable

```csharp
IAsyncEnumerable<string> source = GetEventsAsync();
IReactiveEventStream<string> stream =
    ReactiveStreamBridge.CreateReactiveStream(source, cancellationToken);
```

---

## 3. Available Operators

| Operator | Description |
|----------|-------------|
| `Where(predicate)` | Filter events |
| `Select(transform)` | Transform/map events |
| `SelectMany(transform)` | Flat-map (one-to-many) |
| `Buffer(windowPolicy)` | Collect into batches |
| `Throttle(policy)` | Rate-limit (throttle/debounce/sample) |
| `DistinctUntilChanged()` | Suppress consecutive duplicates |
| `Merge(other)` | Combine two streams |
| `Zip(other)` | Pair elements from two streams |
| `Switch()` | Switch to latest inner stream |
| `Retry(maxAttempts)` | Retry on error |
| `Catch(handler)` | Error recovery |
| `ToAsyncEnumerable(ct)` | Convert back to IAsyncEnumerable |

---

## 4. Window Policies

### Tumbling Window (Time-Based)

Collects events over a fixed time interval:

```csharp
stream.Buffer(RxWindowPolicy.Tumbling(TimeSpan.FromSeconds(5)))
```

### Count Window

Collects a fixed number of events:

```csharp
stream.Buffer(RxWindowPolicy.Count(100))
```

---

## 5. Throttle Policies

```csharp
// Throttle: emit at most one event per interval
stream.Throttle(new RxThrottlePolicy
{
    Mode = ThrottleMode.Throttle,
    Interval = TimeSpan.FromMilliseconds(500)
})

// Debounce: emit after interval of silence
stream.Throttle(new RxThrottlePolicy
{
    Mode = ThrottleMode.Debounce,
    Interval = TimeSpan.FromMilliseconds(200)
})

// Sample: emit latest value every interval
stream.Throttle(new RxThrottlePolicy
{
    Mode = ThrottleMode.Sample,
    Interval = TimeSpan.FromSeconds(1)
})
```

---

## 6. Bridge Conversions

Convert between different async paradigms using `ReactiveStreamBridge`:

### IAsyncEnumerable → IObservable

```csharp
IObservable<T> observable = ReactiveStreamBridge.ToObservable(asyncEnumerable, ct);
```

### IObservable → IAsyncEnumerable

```csharp
IAsyncEnumerable<T> asyncEnum = ReactiveStreamBridge.ToAsyncEnumerable(observable, ct);
```

### ChannelReader → IObservable

```csharp
IObservable<T> observable = ReactiveStreamBridge.ToObservable(channelReader, ct);
```

### IAsyncEnumerable → IReactiveEventStream

```csharp
IReactiveEventStream<T> stream = ReactiveStreamBridge.CreateReactiveStream(asyncEnum, ct);
```

---

## 7. Composition Example

```csharp
var reactive = coordinator.AsReactive<SensorReading>(
    "iot.sensors.temperature.v1", "dashboard-group", ct);

// Filter → Transform → Buffer → Process
await foreach (var batch in reactive
    .Where(r => r.Envelope.Payload.Temperature > 50)
    .Select(r => r.Envelope.Payload)
    .Buffer(RxWindowPolicy.Count(10))
    .ToAsyncEnumerable(ct))
{
    Console.WriteLine($"Batch of {batch.Count} high-temp readings");
    await UpdateDashboardAsync(batch);
}
```

---

## 8. Hot vs Warm Streams

- **Warm**: The default. Events flow when you start iterating (`await foreach`). If no consumer is attached, events are not buffered.
- **Hot**: You can create a continuously-active stream by running the iterator in a background task. Events may be dropped if the consumer is slower than production rate.

For hot stream patterns, use `Channel<T>` as a buffer:

```csharp
var channel = Channel.CreateBounded<T>(1024);
_ = Task.Run(async () =>
{
    await foreach (var item in reactive.ToAsyncEnumerable(ct))
        await channel.Writer.WriteAsync(item, ct);
    channel.Writer.Complete();
});

// Multiple consumers can read from channel.Reader
```

---

## 9. No Rx.NET Dependency

The reactive layer uses only built-in .NET types:
- `IAsyncEnumerable<T>` (C# 8+)
- `Channel<T>` (System.Threading.Channels)
- `IObservable<T>` / `IObserver<T>` (System namespace)

No external NuGet packages required.

---

## 10. Related Examples

- `ReactiveStreamExample.cs` — Reactive operators demo
- `ReactiveConversionsExample.cs` — Bridge conversions demo

## 11. Related Documentation

- [PipelineGuide.md](PipelineGuide.md) — Consumer pipeline
- [InterceptorsGuide.md](InterceptorsGuide.md) — Interceptor middleware
