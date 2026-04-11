# Beep Streaming Platform — Getting Started Guide

## What is Beep Streaming?

Beep Streaming is a lightweight, embeddable event streaming platform for .NET applications. It provides Kafka-like capabilities — topics, partitions, consumer groups, replication, and failover — without external infrastructure dependencies.

**Key features:**
- In-process or multi-node clustering
- Kafka-style `.properties` text configuration
- Partitioned topics with configurable replication
- Consumer groups with automatic rebalance
- Exactly-once, at-least-once, at-most-once delivery semantics
- Interceptor pipeline (producers and consumers)
- Dead-letter queue, retry policies, circuit breaker
- Schema registry with compatibility checks
- File-based configuration (no hardcoded settings)

---

## Installation

Add the NuGet package:

```
dotnet add package TheTechIdea.Beep.StreamingEvents
```

---

## 1. Single-Node Quick Start

### Minimal (No Config)

```csharp
using TheTechIdea.Beep.StreamandEvents;

// Create an in-memory node — one line
var node = BeepStreaming.CreateInMemory();

// The node wraps an EventStreamingCoordinator that handles everything
var coordinator = ((BeepStreamingNode)node).Coordinator;

// Register a topic
coordinator.RegisterTopic(new TopicDescriptor
{
    TopicName = "orders",
    PartitionCount = 4,
    RetentionPolicy = "7d"
});

// Publish
await coordinator.PublishAsync(new EventEnvelope<OrderPlaced>
{
    Topic = "orders",
    PartitionKey = "order-123",
    Payload = new OrderPlaced { OrderId = "123", Amount = 99.99m }
});

// Consume
var subscription = new SubscriptionDescriptor
{
    TopicName = "orders",
    GroupPolicy = new ConsumerGroupPolicy { GroupId = "order-processor" }
};

await foreach (var evt in coordinator.StreamAsync<OrderPlaced>(subscription))
{
    Console.WriteLine($"Received order: {evt.Payload.OrderId}");
}
```

### From Config File

Create `node.properties`:
```properties
node.id=my-node
node.role=ControllerBroker
node.default.partition.count=4
node.channel.capacity=50000
```

```csharp
var node = BeepStreaming.CreateFromConfig("node.properties");
```

If you are using the console `init` flow or the web Local Runtime page instead of hand-writing config, see [RuntimeConfigurationGuide.md](RuntimeConfigurationGuide.md) for the precedence rules, starter-profile intents, and the difference between local runtime config, registered nodes, and admin setup persistence.

---

## 2. Cluster Quick Start

### From Config File

Create `cluster.properties`:
```properties
# Cluster identity
cluster.id=my-cluster
cluster.min.nodes=1

# 3 nodes
cluster.nodes.0.id=node-0
cluster.nodes.0.role=ControllerBroker
cluster.nodes.1.id=node-1
cluster.nodes.1.role=Broker
cluster.nodes.2.id=node-2
cluster.nodes.2.role=Broker

# Replication
replication.factor=2
replication.min.insync.replicas=1
replication.acks=Leader
```

```csharp
var cluster = BeepStreaming.CreateClusterFromConfig("cluster.properties");
await cluster.StartAsync();

// Publish through the cluster (auto-routes to correct partition leader)
await cluster.PublishAsync(new EventEnvelope<OrderPlaced>
{
    Topic = "orders",
    PartitionKey = "order-456",
    Payload = new OrderPlaced { OrderId = "456", Amount = 49.99m }
});

// Consume through the cluster
await foreach (var evt in cluster.ConsumeAsync<OrderPlaced>("orders", "my-group"))
{
    Console.WriteLine($"Processed: {evt.Payload.OrderId}");
}

// Graceful shutdown
await cluster.StopAsync();
```

### Programmatic Cluster

```csharp
var cluster = BeepStreaming.CreateInMemoryCluster(
    nodeCount: 3,
    replicationFactor: 2);
await cluster.StartAsync();
```

---

## 3. Configuration System

Beep Streaming uses Kafka-style `.properties` files for all configuration:

```properties
# Comment lines start with #
key=value
```

### Loading Config

```csharp
var config = BeepStreamConfigFile.Load("cluster.properties");
```

### Merging Configs (Environment Overrides)

```csharp
var base = BeepStreamConfigFile.Load("config/base.properties");
var prod = BeepStreamConfigFile.Load("config/production.properties");
var final = BeepStreamConfigFile.MergeAll(base, prod);
```

### Exporting Config

```csharp
var config = BeepStreamConfigFile.FromClusterConfig(clusterConfig);
config.Save("exported.properties");
```

See [ConfigurationReference.md](ConfigurationReference.md) for the complete key reference.

---

## 4. Topics

Topics are partitioned, replicated message streams.

### Creating Topics via Config

Create `topic-orders.properties`:
```properties
topic.name=orders
topic.partition.count=12
topic.replication.factor=3
topic.retention.policy=30d
topic.compacted=false
topic.owner.service=order-service
```

```csharp
var config = BeepStreamConfigFile.Load("topic-orders.properties");
var topicDescriptor = config.ToTopicDescriptor();
coordinator.RegisterTopic(topicDescriptor);
```

### Topic Naming Convention

Use domain-driven naming: `{domain}.{aggregate}.{event}.v{version}`

```
orders.order.OrderPlaced.v1
inventory.product.StockUpdated.v2
payments.payment.PaymentProcessed.v1
```

---

## 5. Consumer Groups

Consumer groups enable parallel processing with automatic partition assignment.

### Config-Based Consumer

Create `consumer-fulfillment.properties`:
```properties
consumer.topic=orders.order.OrderPlaced.v1
consumer.group.id=order-fulfillment
consumer.delivery.semantics=AtLeastOnce
consumer.ack.strategy=AfterHandler
consumer.max.concurrency=4
consumer.preserve.ordering=true
```

```csharp
var config = BeepStreamConfigFile.Load("consumer-fulfillment.properties");
var subscription = config.ToSubscriptionDescriptor();

await foreach (var evt in coordinator.StreamAsync<OrderPlaced>(subscription))
{
    await ProcessOrder(evt.Payload);
}
```

---

## 6. Retry Policies

### Config-Based Retry

Create `retry.properties`:
```properties
retry.max.attempts=5
retry.base.delay=2s
retry.backoff.mode=Exponential
retry.max.delay=120s
retry.dead.letter.on.exhaustion=true
```

```csharp
var config = BeepStreamConfigFile.Load("retry.properties");
var retryPolicy = config.ToRetryPolicy();

// Use with consume
await foreach (var evt in cluster.ConsumeAsync<OrderPlaced>("orders", "my-group", retryPolicy))
{
    // Processing with retry protection
}
```

---

## 7. Monitoring & Health

### Node Health

```csharp
var health = node.GetHealth();
Console.WriteLine($"Node {health.NodeId}: {health.Status}");
Console.WriteLine($"  Messages In:  {health.TotalMessagesIn}");
Console.WriteLine($"  Messages Out: {health.TotalMessagesOut}");
Console.WriteLine($"  Pending:      {health.PendingMessages}");
```

### Cluster Health

```csharp
var health = cluster.GetHealth();
Console.WriteLine($"Cluster {health.ClusterId}: {health.Status}");
Console.WriteLine($"  Healthy Nodes: {health.HealthyNodes}/{health.TotalNodes}");
```

### Cluster Metadata

```csharp
var metadata = cluster.GetMetadata();
foreach (var assignment in metadata.Assignments)
{
    Console.WriteLine($"  {assignment.Topic}[{assignment.Partition}] → leader={assignment.LeaderNodeId}");
}
```

---

## 8. Lifecycle Events

### Node Status Changes

```csharp
node.StatusChanged += (sender, args) =>
{
    Console.WriteLine($"Node {args.NodeId}: {args.PreviousStatus} → {args.CurrentStatus}");
};
```

### Cluster Topology Changes

```csharp
cluster.TopologyChanged += (sender, args) =>
{
    Console.WriteLine($"Cluster {args.ClusterId}: {args.Reason}");
    if (args.AddedNodeIds.Count > 0)
        Console.WriteLine($"  Added: {string.Join(", ", args.AddedNodeIds)}");
    if (args.RemovedNodeIds.Count > 0)
        Console.WriteLine($"  Removed: {string.Join(", ", args.RemovedNodeIds)}");
};
```

---

## 9. Choosing a Storage Provider

By default, Beep Streaming stores all data in memory. For durability across restarts, choose a storage provider.

| Provider | Best For | Durability | Dependencies |
|----------|----------|------------|--------------|
| `memory` | Dev/test, ephemeral streams | None (lost on restart) | None |
| `file`   | Production, Kafka-style logs | Append-only segments on disk | None |
| `sqlite` | Embedded apps, moderate throughput | WAL-mode SQLite database | `Microsoft.Data.Sqlite` |
| `litedb` | Simple embedded scenarios | LiteDB document store | `LiteDB` |

### Via Config File

```properties
# file-storage.properties
storage.type=file
storage.file.data.dir=./data/streams
storage.file.segment.max.bytes=104857600

# Optional: enable tiered storage on the same single-node runtime path
# tier.enabled=true
# tier.object.store.provider=filesystem   # or objectstore / beep
# tier.object.store.base.path=./data/tier-objects   # filesystem only
```

```csharp
var node = BeepStreaming.CreateFromConfig("file-storage.properties");
```

When `storage.type` resolves to a durable provider, or when `tier.enabled=true`, `CreateFromConfig(...)`
uses the shared single-node runtime bootstrap that wires storage-backed broker services, payload storage,
and optional tier migration.

In the shared bootstrap, `tier.object.store.provider=filesystem` stores migrated segments on disk, while
`tier.object.store.provider=objectstore` (or `beep`) routes tier blobs through the `IBeepObjectStore` API.

### Programmatic

```csharp
var storage = new FileBasedStorageProvider(new Dictionary<string, string>
{
    ["storage.file.data.dir"] = "./data/streams"
});
var node = BeepStreaming.CreateWithStorage(storage);
```

`CreateWithStorage(...)` now uses that same shared single-node runtime bootstrap, so durable code-first
and durable config-first startup behave consistently.

See [StorageProviders.md](StorageProviders.md) for detailed configuration, architecture, and custom provider implementation.

---

## Next Steps

- **[ConfigurationReference.md](ConfigurationReference.md)** — Complete configuration key reference
- **[StorageProviders.md](StorageProviders.md)** — Storage provider deep dive
- **[PipelineGuide.md](PipelineGuide.md)** — ManagedConsumer, backpressure, and outbox pattern
- **[ReactiveStreaming.md](ReactiveStreaming.md)** — Reactive operators and windowing
- **[ArchitectureOverview.md](ArchitectureOverview.md)** — Full platform architecture
- **[Examples/](../Examples/)** — Working code examples with config files
- **[ClusterOperations.md](ClusterOperations.md)** — Advanced cluster management guide
