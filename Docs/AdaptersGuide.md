---
help_file: adapters.html
---

# Beep Streaming — Adapters Guide

> Authoritative source for the `IBrokerAdapter` contract, adapter taxonomy,
> `TenantAwareBrokerAdapter` (including the QUOTA-1 fix), `FederatedBrokerAdapter`
> mirror loop, `EdgeStreamAdapter`, and `GrpcStreamAdapter`.

---

## 1. IBrokerAdapter Contract

All broker adapters implement this interface:

```csharp
public interface IBrokerAdapter
{
    string BrokerType { get; }

    Task ConnectAsync(CancellationToken ct = default);
    Task DisconnectAsync(CancellationToken ct = default);

    Task<bool> TopicExistsAsync(string topic, CancellationToken ct = default);
    Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken ct = default);
    Task DeleteTopicAsync(string topic, CancellationToken ct = default);

    Task<PublishResult>                PublishAsync(BrokerPublishRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<PublishResult>> PublishBatchAsync(IEnumerable<BrokerPublishRequest> requests, CancellationToken ct = default);

    IAsyncEnumerable<BrokerMessage>    SubscribeAsync(BrokerSubscribeRequest request, CancellationToken ct = default);

    Task AckAsync(BrokerAckRequest request, CancellationToken ct = default);
    Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken ct = default);
}
```

---

## 2. Adapter Taxonomy

| Adapter | `BrokerType` | Layer | Purpose |
|---------|-------------|-------|---------|
| `InMemoryBrokerAdapter` | `"in-memory"` | Storage | Tests and single-process deployments |
| `StorageBackedBrokerAdapter` | `"storage-backed"` | Storage | Durable WAL via `IStorageProvider` |
| `TenantAwareBrokerAdapter` | `"tenant-aware"` | Decorator | Multi-tenant isolation, quota, rate-limit |
| `FederatedBrokerAdapter` | `"federated"` | Router | Spans multiple named brokers via routing table |
| `EdgeStreamAdapter<T>` | n/a | Bridge | SignalR / edge server-push bridging |
| `GrpcStreamAdapter` | n/a | Bridge | gRPC bidirectional stream bridging |

---

## 3. TenantAwareBrokerAdapter

Decorates any inner `IBrokerAdapter` with multi-tenant concerns:

- Translates logical topic names → physical names (`tenant-id__topic-name`)
- Blocks publish/subscribe for **suspended tenants** (`TenantSuspendedException`)
- Calls `QuotaEnforcementService.CheckPublish` **before** the rate limiter (QUOTA-1 fix)
- Stamps `x-tenant-id` header on every received message

```csharp
var adapter = new TenantAwareBrokerAdapter(
    inner:         innerAdapter,
    resolver:      tenantTopicResolver,
    registry:      tenantStreamRegistry,
    quotaService:  quotaEnforcementService,   // optional; enables QUOTA-1 enforcement
    logger:        logger);
```

### 3.1 TenantSuspendedException

Thrown by both `PublishAsync` and `SubscribeAsync` when the tenant's status
is `Suspended`:

```csharp
try
{
    await adapter.PublishAsync(request, ct);
}
catch (TenantSuspendedException ex)
{
    // ex.TenantId         — the suspended tenant
    // ex.SuspensionReason — reason stored at suspension time
    Console.WriteLine($"Tenant {ex.TenantId} is suspended: {ex.SuspensionReason}");
}
```

### 3.2 QUOTA-1 Fix

Before the Sprint-02 QUOTA-1 fix, `TenantAwareBrokerAdapter.PublishAsync` only
applied the token-bucket rate limiter. The quota check was missing, so hard
storage and message-rate quotas were never enforced.

**Fix**: `CheckPublish` is now called _before_ `AcquireAsync`:

```csharp
// QUOTA-1: enforce publish quota before forwarding
var quotaResult = _quotaService.CheckPublish(tenantId, request.PayloadBytes?.Length ?? 0);
if (!quotaResult.Allowed)
{
    if (quotaResult.Enforcement == QuotaEnforcement.Hard)
        throw new QuotaExceededException(tenantId, quotaResult.Resource, quotaResult.Message);
    _logger?.LogWarning("Soft quota breached for tenant '{TenantId}': {Msg}", tenantId, quotaResult.Message);
}
// then rate-limiter AcquireAsync ...
```

---

## 4. FederatedBrokerAdapter

Routes publish/subscribe across multiple named adapters using a `BrokerRoutingTable`:

```csharp
var routing = new BrokerRoutingTable();
routing.AddRoute("orders.*",  "broker-a");
routing.AddRoute("events.*",  "broker-b");
routing.AddDefaultBroker("broker-a");

var federated = new FederatedBrokerAdapter(
    routingTable: routing,
    adapters: new Dictionary<string, IBrokerAdapter>
    {
        ["broker-a"] = brokerA,
        ["broker-b"] = brokerB
    });
```

### 4.1 Topic Mirroring

Start a one-way mirror loop from a source topic on one adapter to a sink topic
on another:

```csharp
// IBrokerFederation is also implemented by FederatedBrokerAdapter
await fed.StartMirrorAsync("orders", sourceBroker: "broker-a", sinkBroker: "broker-b", ct);

// Stop the mirror at any time
await fed.StopMirrorAsync("orders");
```

The mirror loop uses `SubscribeAsync` on the source and `PublishAsync` on the
sink. It runs as a background Task until cancelled.

### 4.2 Runtime Routing Updates

```csharp
var newTable = new BrokerRoutingTable();
newTable.AddRoute("orders.*", "broker-c");  // re-route orders to broker-c
fed.UpdateRoutingTable(newTable);           // atomic swap, existing tasks unaffected
```

---

## 5. EdgeStreamAdapter

Bridges `EventStreamingCoordinator` to SignalR hub methods via `IEdgeStreamServer<T>`
and `IEdgeStreamClient<T>`:

```csharp
// In a SignalR Hub:

// Server → Client streaming
public IAsyncEnumerable<EventEnvelope<SensorReading>> StreamSensors(
    string topicName, CancellationToken ct)
{
    return _edgeAdapter.StreamToClientAsync(topicName, "sensor-hub-group", ct);
    // Auto-acks each delivered envelope before yielding to the caller
}

// Client → Server streaming
public Task UploadReadings(
    IAsyncEnumerable<EventEnvelope<SensorReading>> stream, CancellationToken ct)
{
    return _edgeAdapter.StreamFromClientAsync("sensor-readings", stream, ct);
}
```

`EdgeStreamAdapter` **auto-acknowledges** each event as it is yielded to the
caller. If you need explicit ack control, consume directly via
`IStreamEndpoint.StreamAsync` and handle `AckContext` yourself.

---

## 6. GrpcStreamAdapter

Connects a client process to a remote Beep Streaming gRPC endpoint:

```csharp
var grpcConfig = new DefaultGrpcStreamConfig(
    consumerGroup: "fulfillment-svc",
    useTls: false);

var channelPool = new DefaultGrpcChannelPool(grpcConfig);
await using var adapter = new GrpcStreamAdapter(
    new Uri("https://localhost:5001"),
    channelPool);

await adapter.ConnectAsync(ct);
await adapter.EnsureTopicAsync(new TopicDescriptor
{
    TopicName = "orders.placed",
    PartitionCount = 3
}, ct);
```

The adapter translates `ProtoEnvelope` into broker-facing publish / subscribe
contracts such as `BrokerPublishRequest`, `BrokerSubscribeRequest`, and
`BrokerMessage` before forwarding to the coordinator/runtime.
