---
help_file: produce-consume.html
---

# Beep Streaming — Produce & Consume Guide

> Authoritative source for `BeepStreaming.PublishAsync` / `SubscribeAsync` signatures,
> envelope format, partition key selection, and consumer group registration.
> For the interactive CLI reference see the corresponding Help page.

---

## 1. Publish

### 1.1 Typed PublishAsync

```csharp
// coordinator is EventStreamingCoordinator, obtained from the node
var result = await coordinator.PublishAsync(new EventEnvelope<OrderPlaced>
{
    EventType    = "ecommerce.order.OrderPlaced",  // dot-notation event type
    Topic        = "orders",                        // target topic
    PartitionKey = "customer-42",                   // routing key (see §3)
    Payload      = new OrderPlaced("ORD-001", "customer-42", 99.95m, DateTime.UtcNow)
});

// Result
bool   success = result.Success;
string eventId = result.EventId;             // server-assigned GUID
long   offset  = result.Offset;             // assigned partition offset
```

### 1.2 PublishResult Fields

| Field | Type | Description |
|-------|------|-------------|
| `Success` | bool | `true` when the broker accepted the message |
| `EventId` | string | Server-assigned unique event identifier |
| `Offset` | long | Partition offset the message was written to |
| `Partition` | int | Partition number the message landed on |
| `ErrorMessage` | string? | Non-null when `Success = false` |

### 1.3 Batch Publish

```csharp
var requests = Enumerable.Range(0, 100).Select(i => new EventEnvelope<OrderPlaced>
{
    EventType    = "ecommerce.order.OrderPlaced",
    Topic        = "orders",
    PartitionKey = $"customer-{i % 10}",
    Payload      = new OrderPlaced($"ORD-{i:D3}", $"customer-{i % 10}", i * 9.99m, DateTime.UtcNow)
});

var results = await coordinator.PublishBatchAsync(requests);
int successCount = results.Count(r => r.Success);
```

---

## 2. Event Envelope Format

```csharp
public class EventEnvelope<T>
{
    // Required
    public string EventType    { get; set; }   // dot-notation type descriptor
    public string Topic        { get; set; }   // destination topic

    // Optional — set by producer if known, filled in by broker on success
    public string  EventId     { get; set; }   // idempotency key (GUID if omitted)
    public string  PartitionKey { get; set; }  // routing key (see §3)
    public T       Payload     { get; set; }   // strongly typed payload

    // Headers — arbitrary key/value metadata
    public Dictionary<string, string> Headers { get; set; } = new();

    // Filled in by broker
    public DateTimeOffset Timestamp  { get; set; }
    public long           Offset     { get; set; }
    public int            Partition  { get; set; }
}
```

### Well-Known Headers

| Header | Set By | Purpose |
|--------|--------|---------|
| `x-tenant-id` | TenantIsolationInterceptor | Tenant identifier |
| `x-correlation-id` | CorrelationInterceptor | Request correlation chain |
| `traceparent` | W3CTraceInterceptor | W3C distributed trace ID |
| `x-claim-check-id` | ClaimCheckInterceptor | Pointer to off-loaded payload |
| `Content-Type` | Serializer | Payload MIME type (e.g. `application/json`) |

---

## 3. Partition Key Selection

The `PartitionKey` determines which partition a message is routed to. Choose a key that:

- **Puts related events on the same partition** (e.g., all events for a given order, customer, or device)
- **Has sufficient cardinality** to distribute load evenly across partitions
- **Is stable** for the lifetime of the entity

```csharp
// ✅ Good — routes all events for one customer together
PartitionKey = $"customer-{customerId}"

// ✅ Good — routes all events for one device together
PartitionKey = $"device-{deviceId}"

// ❌ Poor — low cardinality, causes hot partitions
PartitionKey = "us-east-1"
```

If `PartitionKey` is `null`, the broker assigns a partition using round-robin.

---

## 4. Subscribe and ConsumeAsync

### 4.1 Simple ConsumeAsync

```csharp
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

await coordinator.ConsumeAsync<OrderPlaced>(
    new SubscriptionDescriptor
    {
        TopicName          = "orders",
        DeliverySemantics  = DeliverySemantics.AtLeastOnce,
        AckStrategy        = AckStrategy.AfterHandler,
        GroupPolicy        = new ConsumerGroupPolicy
        {
            GroupId          = "order-processor",
            MaxConcurrency   = 4,
            PreserveOrdering = false,
            AutoCommit       = true
        }
    },
    handler: async (received, ct) =>
    {
        var order = received.Envelope.Payload;
        Console.WriteLine($"Processing order {order.OrderId}");
        await ProcessOrderAsync(order, ct);
    },
    cts.Token);
```

### 4.2 SubscriptionDescriptor Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `TopicName` | string | required | Topic to subscribe to |
| `DeliverySemantics` | enum | `AtLeastOnce` | Delivery guarantee |
| `AckStrategy` | enum | `AfterHandler` | When to acknowledge |
| `GroupPolicy.GroupId` | string | required | Consumer group identifier |
| `GroupPolicy.MaxConcurrency` | int | 1 | Parallel handler instances |
| `GroupPolicy.PreserveOrdering` | bool | `false` | Serialize within partition key |
| `GroupPolicy.AutoCommit` | bool | `true` | Commit offset after handler |
| `GroupPolicy.StartOffset` | enum | `Latest` | `Earliest`, `Latest`, or specific |

### 4.3 Consumer Group Registration

Consumer groups are registered automatically on first `ConsumeAsync` call. Use the **same `GroupId`** across multiple instances to distribute partitions:

```csharp
// Instance A
await coordinator.ConsumeAsync<OrderPlaced>(
    new SubscriptionDescriptor { GroupPolicy = new { GroupId = "order-processor" }, ... }, ...);

// Instance B (same group — partitions are split between A and B)
await coordinator.ConsumeAsync<OrderPlaced>(
    new SubscriptionDescriptor { GroupPolicy = new { GroupId = "order-processor" }, ... }, ...);
```

---

## 5. Delivery Semantics

| Mode | Description | Use When |
|------|-------------|----------|
| `AtMostOnce` | Offset committed before handler; duplicates impossible, loss possible | Metrics, counters |
| `AtLeastOnce` | Offset committed after handler; no loss, duplicates possible | Orders, payments |
| `Exactly Once` | Idempotency store + transaction required; no duplicates, no loss | Financial ledger |

---

## 6. From .properties File

```properties
# Consumer group configuration
consumer.group.id=order-processor
consumer.group.max.concurrency=4
consumer.group.preserve.ordering=false
consumer.group.auto.commit=true
consumer.group.start.offset=latest
consumer.delivery.semantics=at-least-once
consumer.ack.strategy=after-handler
```
