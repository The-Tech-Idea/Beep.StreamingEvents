# Beep Streaming — Examples

Working examples demonstrating the Beep Streaming platform configuration and usage.

The maintained example surface is compiled as part of the solution build. The MCP and Testing & DX samples are also exercised by focused regression tests so the README snippets track the current callable contracts.

## Quick Start

```csharp
// One-liner from config
await using var node = BeepStreaming.CreateFromConfig("single-node.properties");
await node.StartAsync();
```

## Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [SingleNodeExample.cs](SingleNodeExample.cs) | [single-node.properties](single-node.properties) | Basic publish & consume on a single in-memory node |
| [ClusterExample.cs](ClusterExample.cs) | [cluster.properties](cluster.properties) | 3-node cluster with routed publish and consume |
| [TopicConfigExample.cs](TopicConfigExample.cs) | [topic-orders.properties](topic-orders.properties) | Load topic descriptors from config, register, and export |
| [ConsumerGroupExample.cs](ConsumerGroupExample.cs) | [consumer-fulfillment.properties](consumer-fulfillment.properties), [retry.properties](retry.properties) | Consumer group + retry policy from config files |
| [ConfigMergingExample.cs](ConfigMergingExample.cs) | [base.properties](base.properties), [production.properties](production.properties) | Environment-based config layering (dev → prod overrides) |
| [RetryPolicyExample.cs](RetryPolicyExample.cs) | [retry.properties](retry.properties) | Retry policy loading, delay schedule, round-trip export |
| [DynamicNodeExample.cs](DynamicNodeExample.cs) | [cluster.properties](cluster.properties) | Add/remove nodes at runtime, topology change events |

## Configuration Files

| File | Purpose |
|------|---------|
| `single-node.properties` | Minimal single-node configuration |
| `cluster.properties` | 3-node production cluster with replication |
| `topic-orders.properties` | Topic descriptor for order events |
| `consumer-fulfillment.properties` | Consumer group for fulfillment service |
| `retry.properties` | Exponential backoff retry policy |
| `base.properties` | Shared defaults (layering base) |
| `production.properties` | Production overrides (layered on base) |

## Config File Format

Standard `.properties` format — same as Apache Kafka:

```properties
# This is a comment
key=value
dotted.key.name=some-value
duration.key=30s
boolean.key=true
```

**Duration values** support: `ms`, `s`, `m`, `h`, `d` suffixes (e.g., `30s`, `5m`, `7d`).

## Running Examples

These examples use the Beep Streaming public API. To run them in your project:

1. Reference `Beep.StreamingEvents` and `BeepDM` (DataManagementModelsStandard)
2. Copy the `.properties` file(s) for the example you want to run
3. Create any required runtime services such as an `EventStreamingCoordinator` or `IStreamingAdminService`
4. Call the example's `RunAsync(...)` method

```csharp
// ── Core ──
await SingleNodeExample.RunAsync();
await ClusterExample.RunAsync();
await TopicConfigExample.RunAsync();
await ConsumerGroupExample.RunAsync();
await ConfigMergingExample.RunAsync();
await RetryPolicyExample.RunAsync();
await DynamicNodeExample.RunAsync();

// ── Broker Adapters ──
await GrpcAdapterExample.RunAsync();
await FederatedBrokerExample.RunAsync();
await EdgeStreamExample.RunAsync();
await CustomBrokerAdapterExample.RunAsync();
await CircuitBreakerExample.RunAsync();
await TenantAwareExample.RunAsync();

// ── Storage Providers ──
await FileStorageExample.RunAsync();
await SQLiteStorageExample.RunAsync();
await LiteDBStorageExample.RunAsync();
await StorageBackedBrokerExample.RunAsync();

// ── Interceptors & Pipelines ──
await ClaimCheckExample.RunAsync();
await SchemaRegistryExample.RunAsync();
await InterceptorCompositionExample.RunAsync();
await ManagedConsumerExample.RunAsync();
await OutboxPatternExample.RunAsync();
await StreamProcessorPipelineExample.RunAsync();
await CompactedTopicExample.RunAsync();

// ── Reactive & Advanced ──
await ReactiveStreamExample.RunAsync();
await ReactiveConversionsExample.RunAsync();
await SagaExample.RunAsync(coordinator);
await ReplayExample.RunAsync(coordinator);
await TelemetryExample.RunAsync(coordinator);
await SchemaLinterExample.RunAsync(coordinator);
await FullPlatformExample.RunAsync();

// ── Stream Functions & Connectors ──
await StreamFunctionExample.RunAsync(coordinator);
await ConnectorExample.RunAsync(coordinator);

// ── Encryption & Security ──
await EncryptionSecurityExample.RunAsync();

// ── Geo-Replication ──
await GeoReplicationExample.RunAsync();

// ── Key-Value & Object Store ──
await KeyValueStoreExample.RunAsync(coordinator);
await ObjectStoreExample.RunAsync(coordinator);

// ── Rate Limiting & Scheduling ──
await RateLimitingExample.RunAsync();
await SchedulingExample.RunAsync(coordinator);

// ── BeepQL Query Engine ──
await BeepQLExample.RunAsync();

// ── AI / MCP Integration ──
await McpIntegrationExample.RunAsync(adminService);

// ── Alerting ──
await AlertingExample.RunAsync(metricsCollector);

// ── Testing & DX ──
await TestingDxExample.RunAsync();
await PlaygroundExample.RunAsync();
await ConfigValidatorExample.RunAsync();
await MigrationExample.RunAsync(coordinator);
```

## Broker Adapter Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [GrpcAdapterExample.cs](GrpcAdapterExample.cs) | [grpc-adapter.properties](grpc-adapter.properties) | gRPC-based broker adapter with TLS, keepalive, and health probes |
| [FederatedBrokerExample.cs](FederatedBrokerExample.cs) | [federated-broker.properties](federated-broker.properties) | Multi-broker routing with glob patterns and topic mirroring |
| [EdgeStreamExample.cs](EdgeStreamExample.cs) | — | SignalR-style server↔client bidirectional streaming via EdgeStreamAdapter |
| [CustomBrokerAdapterExample.cs](CustomBrokerAdapterExample.cs) | — | `IBrokerAdapter` decorator pattern (LoggingBrokerAdapter) and adapter composition |
| [CircuitBreakerExample.cs](CircuitBreakerExample.cs) | [circuit-breaker.properties](circuit-breaker.properties) | Circuit breaker state transitions, manual trip/reset, config-file loading |
| [TenantAwareExample.cs](TenantAwareExample.cs) | [tenant-aware.properties](tenant-aware.properties) | Multi-tenant isolation, rate limiting, tenant suspension/reactivation |

## Broker Adapter Config Files

| File | Purpose |
|------|---------|
| `grpc-adapter.properties` | gRPC adapter with TLS, keepalive, retry, health probes |
| `federated-broker.properties` | Two adapters with routing rules and mirroring |
| `tenant-aware.properties` | Multi-tenant with rate limiting and prefix resolver |
| `circuit-breaker.properties` | Failure threshold, open duration, half-open probes |

## Storage Provider Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [FileStorageExample.cs](FileStorageExample.cs) | [file-storage.properties](file-storage.properties) | Kafka-style append-only log segments with binary format |
| [SQLiteStorageExample.cs](SQLiteStorageExample.cs) | [sqlite-storage.properties](sqlite-storage.properties) | WAL-mode SQLite storage, table per partition |
| [LiteDBStorageExample.cs](LiteDBStorageExample.cs) | [litedb-storage.properties](litedb-storage.properties) | LiteDB embedded document storage |
| [StorageBackedBrokerExample.cs](StorageBackedBrokerExample.cs) | — | Storage-backed broker adapter with Channel fan-out |

## Storage Config Files

| File | Purpose |
|------|---------|
| `file-storage.properties` | File-based storage with segment size and index interval |
| `sqlite-storage.properties` | SQLite WAL-mode with batch size tuning |
| `litedb-storage.properties` | LiteDB embedded storage |

## Interceptor & Pipeline Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [ClaimCheckExample.cs](ClaimCheckExample.cs) | — | Claim-check pattern for large payloads (1 KB threshold demo) |
| [SchemaRegistryExample.cs](SchemaRegistryExample.cs) | — | Schema registration, validation, and compatibility checks |
| [InterceptorCompositionExample.cs](InterceptorCompositionExample.cs) | — | Full interceptor stack: Tenant → Schema → Correlation → W3C → ClaimCheck → Telemetry |
| [ManagedConsumerExample.cs](ManagedConsumerExample.cs) | [pipeline-consumer.properties](pipeline-consumer.properties) | ManagedConsumer with worker pool, backpressure, retry routing |
| [OutboxPatternExample.cs](OutboxPatternExample.cs) | — | Transactional outbox pattern for reliable publishing |
| [StreamProcessorPipelineExample.cs](StreamProcessorPipelineExample.cs) | — | Fluent pipeline stages: filter → transform → branch → sink |
| [CompactedTopicExample.cs](CompactedTopicExample.cs) | — | Compacted topic with key-value snapshot (latest per key) |

## Pipeline Config Files

| File | Purpose |
|------|---------|
| `pipeline-consumer.properties` | ManagedConsumer with worker pool + backpressure config |

## Reactive & Advanced Pattern Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [ReactiveStreamExample.cs](ReactiveStreamExample.cs) | — | Where → Select → Buffer → Subscribe reactive operator chain |
| [ReactiveConversionsExample.cs](ReactiveConversionsExample.cs) | — | Bridge: IAsyncEnumerable ↔ IObservable ↔ ChannelReader ↔ IReactiveEventStream |
| [SagaExample.cs](SagaExample.cs) | [saga-orchestrator.properties](saga-orchestrator.properties) | Order saga: Reserve → Charge → Ship with compensation and timeout |
| [ReplayExample.cs](ReplayExample.cs) | — | Offset-based, time-range, filtered, and real-time replay modes |
| [TelemetryExample.cs](TelemetryExample.cs) | [telemetry.properties](telemetry.properties) | ActivitySource spans, Counter/Histogram recording, MeterListener |
| [SchemaLinterExample.cs](SchemaLinterExample.cs) | — | CI/dev-time topic + schema validation with StreamSchemaLinter |
| [FullPlatformExample.cs](FullPlatformExample.cs) | [full-platform.properties](full-platform.properties) | End-to-end: storage + outbox + replay + telemetry + sagas + reactive |

## Advanced Config Files

| File | Purpose |
|------|---------|
| `saga-orchestrator.properties` | Saga step definitions with timeouts and compensation |
| `telemetry.properties` | OpenTelemetry exporter, sampling, consumer lag gauge |
| `full-platform.properties` | Complete platform config combining all subsystems |

## Stream Functions & Connectors Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [StreamFunctionExample.cs](StreamFunctionExample.cs) | [stream-function.properties](stream-function.properties) | FunctionManager: self-contained in-memory custom filter, map, and aggregate pipeline wired through `FunctionConfig.ClassName` |
| [ConnectorExample.cs](ConnectorExample.cs) | [connector.properties](connector.properties) | ConnectorManager: custom ISourceConnector / ISinkConnector with full lifecycle (deploy, pause, resume, restart, delete) |

## Stream Functions & Connectors Config Files

| File | Purpose |
|------|---------|
| `stream-function.properties` | Function state store, checkpoint interval, window config |
| `connector.properties` | Connector poll interval, batch size, error tolerance |

## Encryption & Security Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [EncryptionSecurityExample.cs](EncryptionSecurityExample.cs) | [encryption.properties](encryption.properties) | AES-256-GCM encryption, FileKeyStore, key rotation, OIDC authentication, StreamIdentity roles/scopes |

## Encryption & Security Config Files

| File | Purpose |
|------|---------|
| `encryption.properties` | Encryption provider, key store path, OIDC authority, per-topic encryption keys |

## Geo-Replication Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [GeoReplicationExample.cs](GeoReplicationExample.cs) | [geo-replication.properties](geo-replication.properties) | ClusterRegistry, active-active + selective replication, conflict resolvers, ReplicationMonitor, ClusterFailoverManager auto/manual failover |

## Geo-Replication Config Files

| File | Purpose |
|------|---------|
| `geo-replication.properties` | Peer cluster endpoints, replication policies, conflict resolution, failover settings |

## Key-Value & Object Store Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [KeyValueStoreExample.cs](KeyValueStoreExample.cs) | [kv-store.properties](kv-store.properties) | BeepKeyValueStore&lt;T&gt;: put/get/update/history/watch/purge with KvBucketConfig (max history, TTL) |
| [ObjectStoreExample.cs](ObjectStoreExample.cs) | [object-store.properties](object-store.properties) | BeepStreaming.CreateObjectStore(...): chunked upload, SHA-256 checksums, put/get/list/watch/delete with ObjectBucketConfig |

## Key-Value & Object Store Config Files

| File | Purpose |
|------|---------|
| `kv-store.properties` | KV bucket max history, TTL, max keys, max size |
| `object-store.properties` | Object store chunk size, max object size, checksum algorithm |

## Rate Limiting & Scheduling Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [RateLimitingExample.cs](RateLimitingExample.cs) | [rate-limiting.properties](rate-limiting.properties) | TokenBucketRateLimiter per-client config, QuotaEnforcementService with hard/soft enforcement, tenant quotas |
| [SchedulingExample.cs](SchedulingExample.cs) | [scheduling.properties](scheduling.properties) | MessageSchedulerService: schedule (absolute), delay (relative), cancel, list pending |

## Rate Limiting & Scheduling Config Files

| File | Purpose |
|------|---------|
| `rate-limiting.properties` | Token bucket rates, burst multiplier, tenant quota enforcement |
| `scheduling.properties` | Scheduler check interval, max pending, delivery timeout |

## BeepQL Query Engine Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [BeepQLExample.cs](BeepQLExample.cs) | [beepql.properties](beepql.properties) | Lexer → Parser → QueryPlanner → QueryExecutor; pull queries, push queries (EMIT CHANGES), EXPLAIN, windowed aggregations, JOINs, CREATE STREAM / MATERIALIZED VIEW / DROP |

## BeepQL Config Files

| File | Purpose |
|------|---------|
| `beepql.properties` | Query timeout, max rows, push query buffer, materialized views |

## AI / MCP Integration Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [McpIntegrationExample.cs](McpIntegrationExample.cs) | [mcp.properties](mcp.properties) | DI-style `BeepMcpServer` composition, JSON-RPC 2.0 handshake, tool/resource/prompt providers, and `NaturalLanguageQueryBridge` query context generation |

## MCP Config Files

| File | Purpose |
|------|---------|
| `mcp.properties` | MCP server transport/protocol, tools/resources/prompts toggles, NL bridge |

## Observability & Alerting Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [AlertingExample.cs](AlertingExample.cs) | [alerting.properties](alerting.properties) | AlertManager: rules (threshold + severity), WebhookAlertChannel, DelegateAlertChannel, silence/evaluation/history |

## Alerting Config Files

| File | Purpose |
|------|---------|
| `alerting.properties` | Alert rules (metric, threshold, severity, cooldown), webhook notification channels |

## Testing & Developer Experience Examples

| Example | Config Files | Description |
|---------|-------------|-------------|
| [TestingDxExample.cs](TestingDxExample.cs) | — | BeepTestKit with async assertions, MockBroker inspection via offsets/payload bytes, ChaosEngine failure injection, and BenchmarkSuite latency/throughput runs |
| [PlaygroundExample.cs](PlaygroundExample.cs) | [playground.properties](playground.properties) | PlaygroundMode: zero-config demo with auto-created topics, seed data, auto-shutdown |
| [ConfigValidatorExample.cs](ConfigValidatorExample.cs) | — | ConfigValidator: built-in + custom IConfigRule, validate BeepStreamingOptions and config files |
| [MigrationExample.cs](MigrationExample.cs) | [migration.properties](migration.properties) | KafkaMigrationAssistant: analyse → plan → execute with topic mapping and progress reporting |

## Testing & DX Config Files

| File | Purpose |
|------|---------|
| `playground.properties` | Demo topics, seed data, auto-shutdown timer |
| `migration.properties` | Kafka source bootstrap, topic mapping, exclude patterns |

## See Also

### Markdown Reference Guides

- [Configuration Reference](../Docs/ConfigurationReference.md) — Complete key reference
- [Getting Started Guide](../Docs/GettingStarted.md) — Step-by-step introduction
- [Storage Providers Guide](../Docs/StorageProviders.md) — Storage provider deep dive
- [Interceptors Guide](../Docs/InterceptorsGuide.md) — ClaimCheck, schema, tenant isolation
- [Pipeline Guide](../Docs/PipelineGuide.md) — ManagedConsumer, backpressure, outbox
- [Reactive Streaming](../Docs/ReactiveStreaming.md) — Operators, windowing, bridges
- [Sagas Guide](../Docs/SagasGuide.md) — Distributed saga orchestration
- [Replay Guide](../Docs/ReplayGuide.md) — Event replay and reprocessing
- [Telemetry Guide](../Docs/TelemetryGuide.md) — Metrics, tracing, monitoring
- [Architecture Overview](../Docs/ArchitectureOverview.md) — Full platform architecture
- [Cluster Operations](../Docs/ClusterOperations.md) — Advanced cluster management

### HTML Help Pages

- [Stream Functions Guide](../../Help/stream-functions.html) — Filter, map, aggregate, windows
- [Connectors Guide](../../Help/connectors.html) — Source/sink connector development
- [Encryption & Security Guide](../../Help/encryption-security.html) — AES-GCM, key rotation, OIDC
- [Geo-Replication Guide](../../Help/geo-replication.html) — Multi-region replication and failover
- [Key-Value & Object Store Guide](../../Help/kv-object-store.html) — KV buckets and object storage
- [Rate Limiting Guide](../../Help/rate-limiting.html) — Token bucket, quotas, tenant throttling
- [BeepQL Guide](../../Help/beepql.html) — SQL-like streaming query language
- [MCP Integration Guide](../../Help/ai-mcp.html) — AI agent integration via MCP
- [Alerting Guide](../../Help/observability-advanced.html) — Rules, channels, silence, history
- [Testing & DX Guide](../../Help/testing-dx.html) — MockBroker, ChaosEngine, BenchmarkSuite
- [Help Home](../../Help/index.html) — Browse the full HTML documentation site
