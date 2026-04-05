---
help_file: api-reference.html
---

# Beep Streaming — API Reference

> Complete reference for the `TheTechIdea.Beep.StreamingEvents` public API —
> interfaces, DI registration, models, and extension points.

---

## 1. Namespace Tree

```
TheTechIdea.Beep.StreamingEvents
├── IBeepStreamNode
├── IBeepStreamBroker
├── IBeepStreamProducer
├── IBeepStreamConsumer
├── IStorageProvider
├── ISchemaRegistry
├── IHealthContributor
├── ITenantManager
├── ISagaCoordinator
├── IOutboxDispatcher
├── Functions
│   ├── IBeepFunction
│   ├── IStatelessFunction
│   ├── IStatefulFunction
│   └── FunctionManager
├── Connectors
│   ├── ISourceConnector
│   ├── ISinkConnector
│   └── ConnectorManager
├── Security
│   ├── IEncryptionProvider
│   ├── IKeyStore
│   ├── ITokenValidator
│   └── StreamAuthMiddleware
├── GeoReplication
│   ├── GeoReplicationManager
│   ├── IConflictResolver
│   └── ReplicationMonitor
├── KeyValue
│   └── IBeepKeyValueStore<TValue>
├── ObjectStore
│   └── IBeepObjectStore
├── RateLimiting
│   ├── IStreamRateLimiter
│   └── IMessageScheduler
├── Query
│   ├── BeepQLLexer
│   ├── BeepQLParser
│   ├── QueryPlanner
│   └── QueryExecutor
├── Mcp
│   ├── BeepMcpServer
│   ├── McpToolRegistry
│   └── NaturalLanguageQueryBridge
├── Telemetry
│   ├── MetricHistoryStore
│   ├── StreamLineageTracker
│   ├── AlertManager
│   └── StreamTelemetryInstrumentation
├── Testing
│   ├── BeepTestKit
│   ├── ChaosEngine
│   └── BenchmarkSuite
├── Migration
│   └── IMigrationAssistant
├── Models
│   ├── StreamMessage<T>
│   ├── TopicConfig
│   ├── TenantConfig
│   ├── RetryPolicy
│   └── HealthStatus
└── Extensions
    ├── BeepStreamingServiceCollectionExtensions
    └── BeepStreamingHostBuilderExtensions
```

---

## 2. Core Interfaces

| Interface | Purpose |
|-----------|---------|
| `IBeepStreamNode` | Lifecycle — start, stop, and observe the broker node |
| `IBeepStreamBroker` | Admin operations — create topics, manage partitions |
| `IBeepStreamProducer` | Produce messages to a topic |
| `IBeepStreamConsumer` | Consume messages from a topic with group semantics |
| `IStorageProvider` | Pluggable storage backend |
| `ISchemaRegistry` | Register, validate, and evolve message schemas |
| `IHealthContributor` | Report subsystem health status |
| `ITenantManager` | Create and manage tenant namespaces and quotas |
| `ISagaCoordinator` | Define and execute distributed saga workflows |
| `IOutboxDispatcher` | Reliably dispatch outbox entries to the broker |

### Stream Processing Interfaces

| Interface / Class | Purpose |
|-------------------|---------|
| `IBeepFunction` | Base interface for all stream functions (Filter, Map, Aggregate, etc.) |
| `IStatelessFunction` | Stateless function — one-in, one-out processing |
| `IStatefulFunction` | Stateful function with `IFunctionStateStore` access |
| `FunctionManager` | Deploy, undeploy, list, and manage stream function lifecycle |
| `ISourceConnector` | Poll external systems, yield `ConnectorRecord` via `IAsyncEnumerable` |
| `ISinkConnector` | Write records to external systems (`PutAsync`, `FlushAsync`) |
| `ConnectorManager` | Deploy, manage, and monitor source/sink connectors |

### Security & Access Interfaces

| Interface / Class | Purpose |
|-------------------|---------|
| `IEncryptionProvider` | Encrypt/decrypt message payloads (AES-256-GCM default) |
| `IKeyStore` | Manage symmetric encryption keys |
| `ITokenValidator` | Validate JWT/OIDC bearer tokens |
| `StreamAuthMiddleware` | Pipeline middleware for auth enforcement |
| `IStreamRateLimiter` | Token-bucket rate limiting per key |
| `IMessageScheduler` | Schedule or delay message delivery |

### Data Stores & Replication

| Interface / Class | Purpose |
|-------------------|---------|
| `IBeepKeyValueStore<TValue>` | KV store with revision history, watch, and purge |
| `IBeepObjectStore` | Large-object store with SHA-256 checksums |
| `GeoReplicationManager` | Active/passive and active/active cross-cluster replication |
| `IConflictResolver` | Custom conflict resolution for active-active replication |

### Query, AI & Observability

| Interface / Class | Purpose |
|-------------------|---------|
| `BeepQLLexer / BeepQLParser` | Lex and parse BeepQL SQL-like queries |
| `QueryPlanner / QueryExecutor` | Plan and execute queries against streaming topics |
| `BeepMcpServer` | MCP server exposing tools, resources, and prompts to AI agents |
| `NaturalLanguageQueryBridge` | Convert natural language to BeepQL and execute |
| `MetricHistoryStore` | Historical metrics with multi-tier downsampling |
| `StreamLineageTracker` | Data lineage DAG with Mermaid export |
| `AlertManager` | Rule-based alerting with webhook/delegate channels |

### Testing & Migration

| Interface / Class | Purpose |
|-------------------|---------|
| `BeepTestKit` | In-process test harness with MockBroker |
| `ChaosEngine` | Inject latency, failures, and network partitions |
| `BenchmarkSuite` | Standardized throughput and latency benchmarks |
| `IMigrationAssistant` | Analyse, plan, and execute Kafka-to-Beep migrations |

---

## 3. DI Registration

```csharp
// Program.cs — minimal setup
builder.Services.AddBeepStreaming(opts =>
{
    opts.BrokerHost      = "localhost";
    opts.BrokerPort      = 5555;
    opts.StorageProvider = "sqlite";
    opts.StoragePath     = "./data/beep.db";
});

// Full options
builder.Services.AddBeepStreaming(opts =>
{
    opts.BrokerHost              = "node1.prod.example.com";
    opts.BrokerPort              = 5555;
    opts.StorageProvider         = "postgresql";
    opts.ConnectionString        = builder.Configuration.GetConnectionString("BeepDb");
    opts.EnableMultiTenancy      = true;
    opts.EnableSchemaRegistry    = true;
    opts.EnableSagaOrchestration = true;
    opts.MetricsPort             = 9100;
})
.AddHealthContributor<MyDatabaseHealthContributor>()
.AddStorageProvider<MyCustomStorageProvider>();

// Host builder extension (hosted mode)
builder.Host.UseBeepStreamingNode();
```

---

## 4. BeepStreamOptions

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `BrokerHost` | string | `localhost` | Broker host |
| `BrokerPort` | int | `5555` | Broker port |
| `StorageProvider` | string | `sqlite` | Storage backend name |
| `StoragePath` | string | `./data` | Base data directory |
| `ConnectionString` | string? | null | Connection string for remote providers |
| `EnableMultiTenancy` | bool | `false` | Enable tenant namespace isolation |
| `EnableSchemaRegistry` | bool | `false` | Enable schema validation on produce/consume |
| `EnableSagaOrchestration` | bool | `false` | Register saga coordinator and state store |
| `MetricsPort` | int | `0` | Prometheus scrape port (`0` = disabled) |

---

## 5. StreamMessage\<T\>

```csharp
public class StreamMessage<T>
{
    public string                      Key       { get; set; }
    public T                           Value     { get; set; }
    public string                      Topic     { get; set; }
    public int                         Partition { get; set; }
    public long                        Offset    { get; set; }
    public DateTimeOffset              Timestamp { get; set; }
    public IDictionary<string, string> Headers   { get; set; }
    public string                      SchemaName{ get; set; }
}
```

---

## 6. Exception Hierarchy

| Exception | When Thrown |
|-----------|-------------|
| `BeepStreamException` | Base class for all Beep exceptions |
| `BrokerUnavailableException` | Cannot reach the broker after retries |
| `TopicNotFoundException` | Produce/consume on a non-existent topic |
| `SchemaValidationException` | Message fails schema validation |
| `QuotaExceededException` | Tenant message rate or topic count exceeded |
| `SagaFailedException` | All saga compensations exhausted |
| `TenantSuspendedException` | Operation attempted for a suspended tenant |
| `EncryptionException` | Decryption or key-store error |

---

## 7. Admin REST Endpoints

The embedded HTTP admin server is enabled when `AdminPort` is set in options.

| Method | Path | Description |
|--------|------|-------------|
| `POST` | `/topics` | Create a new topic |
| `DELETE` | `/topics/{name}` | Delete a topic |
| `GET` | `/topics` | List all topics |
| `GET` | `/topics/{name}` | Get topic config and stats |
| `GET` | `/status` | Cluster health summary |
| `GET` | `/health` | Kubernetes-compatible liveness probe |
| `GET` | `/metrics` | Prometheus text-format metrics |
| `GET` | `/tenants` | List tenants |
| `POST` | `/tenants` | Create tenant |
| `PUT` | `/tenants/{id}/suspend` | Suspend tenant |
| `PUT` | `/tenants/{id}/resume` | Resume tenant |
| `GET` | `/tenants/{id}/quota` | Get tenant quota |
| `PUT` | `/tenants/{id}/quota` | Update tenant quota |

### POST /topics Request Body

```json
{
  "name": "orders",
  "partitions": 4,
  "replicationFactor": 1,
  "retentionMs": 604800000,
  "compactionEnabled": false
}
```

### GET /status Response

```json
{
  "status": "healthy",
  "nodeId": "node-01",
  "uptimeSeconds": 3600,
  "topicCount": 12,
  "activeConsumerGroups": 4,
  "messagesPerSecond": 1540.2
}
```
