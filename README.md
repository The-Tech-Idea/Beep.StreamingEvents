# Beep Streaming Events

A lightweight, embeddable event streaming platform for .NET — Kafka-like capabilities without external infrastructure.

## Features

- **In-process or multi-node clustering** with leader election and automatic failover
- **Kafka-style `.properties` configuration** — no hardcoded settings
- **Partitioned topics** with configurable replication (ISR, acks, min in-sync)
- **Consumer groups** with automatic rebalance and offset tracking
- **Delivery semantics**: exactly-once, at-least-once, at-most-once
- **Interceptor pipeline**: claim-check, schema validation, tenant isolation, correlation, telemetry
- **Dead-letter queue**, retry topics with exponential backoff, circuit breaker
- **Schema registry** with forward/backward/full compatibility checks
- **Reactive streaming** with LINQ-style operators and windowing
- **Saga orchestration** for distributed workflows with compensation
- **Event replay** for reprocessing and auditing
- **OpenTelemetry instrumentation** with counters, histograms, and tracing

## Target Frameworks

`net8.0` · `net9.0` · `net10.0`

## Quick Start

```csharp
using TheTechIdea.Beep.StreamandEvents;

// In-memory (development)
var node = BeepStreaming.CreateInMemory();

// From config file
var node = BeepStreaming.CreateFromConfig("node.properties");

// Cluster from config
var cluster = BeepStreaming.CreateClusterFromConfig("cluster.properties");
await cluster.StartAsync();
```

## Storage Providers

Choose a storage backend for message durability:

| Provider | Config Value | Best For | Package |
|----------|-------------|----------|---------|
| In-Memory | `memory` | Dev/test | — |
| File-Based | `file` | Production, Kafka-style logs | — |
| SQLite | `sqlite` | Embedded apps | `Microsoft.Data.Sqlite` |
| LiteDB | `litedb` | Simple embedded | `LiteDB` |

```properties
storage.type=file
storage.file.data.dir=./data/streams
```

## Subsystems

| Subsystem | Description |
|-----------|-------------|
| **Storage** | Pluggable persistence (file, SQLite, LiteDB, custom) |
| **Interceptors** | Claim-check, schema validation, tenant isolation, W3C trace context |
| **Pipeline** | ManagedConsumer, worker pool, backpressure, retry routing, outbox |
| **Reactive** | Operators (Where, Select, Buffer, Throttle), windowing, bridge conversions |
| **Sagas** | Step-based orchestration with compensation and timeout |
| **Replay** | Offset-based, time-range, filtered, real-time replay modes |
| **Telemetry** | Counters, histograms, distributed tracing, consumer lag gauge |

## Project Structure

```
Beep.StreamingEvents/
├── Adapters/          # IBrokerAdapter implementations (gRPC, federated, edge)
├── Coordinator/       # EventStreamingCoordinator partials (lifecycle, producer, consumer, etc.)
├── Engine/            # Cluster engine (BeepStreamingCluster, Node, Replication, Watchdog)
├── InMemory/          # In-memory implementations (broker, schema registry, stores)
├── Interceptors/      # ClaimCheck, Schema, Tenant, W3C, Correlation interceptors
├── Pipeline/          # ManagedConsumer, StreamProcessor, backpressure, retry routing
├── Reactive/          # IReactiveEventStream, operators, bridge conversions
├── Replay/            # IStreamReplayer, ReplayRequest/ReplayResult
├── Sagas/             # SagaOrchestrator, SagaStep, ISagaStateStore
├── Sentinel/          # Schema linting (StreamSchemaLinter, TopicNamingPolicy)
├── Storage/           # File, SQLite, LiteDB storage providers
├── Telemetry/         # StreamTelemetryInstrumentation, IConsumerLagMonitor
├── Examples/          # 25+ working examples with config files
├── Docs/              # Markdown reference guides under Beep.StreamingEvents/
└── Help/              # HTML documentation site at repo root
```

## Documentation

Two documentation surfaces currently exist in the repository:

- `Help/` contains the browsable HTML documentation site.
- `Beep.StreamingEvents/Docs/` contains the markdown reference guides.

The links below point to real files in both locations.

| Guide | Description |
|-------|-------------|
| [HTML documentation home](Help/index.html) | Browser-friendly entry point for the full Help site |
| [Getting Started](Beep.StreamingEvents/Docs/GettingStarted.md) | Installation, single-node & cluster quick start |
| [Runtime Bootstrap](Beep.StreamingEvents/Docs/RuntimeBootstrap.md) | Canonical host bootstrap flow across `BeepStreaming`, `BeepStreamHostConfiguration`, and `BeepStreamRuntimeFactory` |
| [Configuration Reference](Beep.StreamingEvents/Docs/ConfigurationReference.md) | Host cascade, config responsibility matrix, and `.properties` key reference |
| [Cluster Operations](Beep.StreamingEvents/Docs/ClusterOperations.md) | Node management, rebalancing, failover |
| [Storage Providers](Beep.StreamingEvents/Docs/StorageProviders.md) | Provider comparison, config, custom providers |
| [Interceptors Guide](Beep.StreamingEvents/Docs/InterceptorsGuide.md) | Claim-check, schema, tenant, composition |
| [Pipeline Guide](Beep.StreamingEvents/Docs/PipelineGuide.md) | ManagedConsumer, backpressure, outbox |
| [Reactive Streaming](Beep.StreamingEvents/Docs/ReactiveStreaming.md) | Operators, windowing, bridge conversions |
| [Sagas Guide](Beep.StreamingEvents/Docs/SagasGuide.md) | Distributed saga orchestration |
| [Replay Guide](Beep.StreamingEvents/Docs/ReplayGuide.md) | Event replay and reprocessing |
| [Telemetry Guide](Beep.StreamingEvents/Docs/TelemetryGuide.md) | Metrics, tracing, monitoring |
| [Architecture Overview](Beep.StreamingEvents/Docs/ArchitectureOverview.md) | Component map, data flow, extension points |
| [Architecture Boundaries](Beep.StreamingEvents/Docs/ArchitectureBoundaries.md) | Ownership rules for cluster, controller, node, and coordinator |

## Examples

See [Examples/README.md](Beep.StreamingEvents/Examples/README.md) for the full example catalog covering:

- Basic node and cluster operations
- Broker adapters (gRPC, federated, edge, circuit breaker, tenant-aware)
- Storage providers (file, SQLite, LiteDB)
- Interceptor composition and pipeline patterns
- Reactive streaming and conversions
- Sagas, replay, telemetry, and schema linting
- Full platform example combining all subsystems

## License

See [LICENSE](LICENSE) for details.
