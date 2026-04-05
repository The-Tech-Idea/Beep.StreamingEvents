---
help_file: architecture.html
---

# Beep Streaming — Architecture Overview

## Platform Overview

Beep Streaming is a lightweight, embeddable event streaming platform for .NET. It provides Kafka-like capabilities without external infrastructure dependencies.

---

## 1. Component Map

```
┌─────────────────────────────────────────────────────────────────────────┐
│                        Beep Streaming Platform                          │
│                                                                         │
│  ┌──────────────────────────┐    ┌──────────────────────────────────┐   │
│  │   BeepStreaming Factory   │    │   BeepStreamConfigFile           │   │
│  │  CreateInMemory()         │    │   .properties parser             │   │
│  │  CreateFromConfig()       │    │                                  │   │
│  │  CreateWithStorage()      │    └──────────────────────────────────┘   │
│  │  CreateCluster()          │                                           │
│  └──────────┬───────────────┘                                           │
│             │                                                            │
│  ┌──────────▼───────────────────────────────────────────────────────┐   │
│  │               EventStreamingCoordinator                          │   │
│  │  ┌─────────┐ ┌──────────┐ ┌──────────┐ ┌────────────────────┐   │   │
│  │  │Producer  │ │Consumer  │ │ Health   │ │  Admin / Topics    │   │   │
│  │  │ Publish  │ │ Consume  │ │ Checks   │ │  CreateTopic       │   │   │
│  │  │ Intercept│ │ Retry    │ │ Heartbeat│ │  DeleteTopic       │   │   │
│  │  └────┬─────┘ └────┬─────┘ └──────────┘ └────────────────────┘   │   │
│  │       │             │                                             │   │
│  │  ┌────▼─────────────▼────────────────────────────────────────┐   │   │
│  │  │              Extensions (Partial Class)                    │   │   │
│  │  │  AsReactive()    ReplayAsync()    CreateSaga()            │   │   │
│  │  │  CreateManagedConsumer()   EnableOutbox()                 │   │   │
│  │  │  EnableTelemetry()   ValidateTopics()                     │   │   │
│  │  └───────────────────────────────────────────────────────────┘   │   │
│  └──────────────────────────────────────────────────────────────────┘   │
│                                                                         │
│  ┌──────────────────────┐  ┌───────────────────┐  ┌─────────────────┐  │
│  │   Broker Layer        │  │   Storage Layer    │  │   Cluster Layer │  │
│  │  IBrokerAdapter       │  │  IStreamStorage    │  │  ClusterRouter  │  │
│  │  InMemoryBroker       │  │  Provider          │  │  PartitionAssign│  │
│  │  StorageBackedBroker  │  │  File / SQLite /   │  │  Replication    │  │
│  │  External adapters    │  │  LiteDB / Custom   │  │  Failover       │  │
│  └──────────────────────┘  └───────────────────┘  └─────────────────┘  │
│                                                                         │
│  ┌──────────────────────┐  ┌───────────────────┐  ┌─────────────────┐  │
│  │   Interceptors        │  │   Pipeline         │  │   Reactive      │  │
│  │  ClaimCheck           │  │  ManagedConsumer   │  │  IReactiveEvent │  │
│  │  SchemaValidation     │  │  WorkerPool        │  │  Stream<T>      │  │
│  │  TenantIsolation      │  │  Backpressure      │  │  Operators      │  │
│  │  W3CTrace             │  │  RetryRouter       │  │  Bridge         │  │
│  │  Correlation          │  │  Outbox            │  │  Conversions    │  │
│  └──────────────────────┘  └───────────────────┘  └─────────────────┘  │
│                                                                         │
│  ┌──────────────────────┐  ┌───────────────────┐  ┌─────────────────┐  │
│  │   Sagas               │  │   Replay           │  │   Telemetry     │  │
│  │  SagaOrchestrator<T>  │  │  StreamReplay      │  │  ActivitySource │  │
│  │  SagaStep<T,E>        │  │  Coordinator       │  │  Meter          │  │
│  │  ISagaStateStore<T>   │  │  ReplayRequest     │  │  Counters       │  │
│  │  Compensation         │  │  Speed Control     │  │  Histograms     │  │
│  └──────────────────────┘  └───────────────────┘  └─────────────────┘  │
│                                                                         │
│  ┌──────────────────────┐  ┌───────────────────┐                        │
│  │   Schema Registry     │  │   Linter           │                        │
│  │  IEventSchemaRegistry │  │  StreamSchemaLinter│                        │
│  │  Compatibility Modes  │  │  Topic validation  │                        │
│  │  Version management   │  │  CI gate support   │                        │
│  └──────────────────────┘  └───────────────────┘                        │
└─────────────────────────────────────────────────────────────────────────┘
```

### 1.1 Ownership Boundaries

The top-level runtime is split into four ownership areas:

- `BeepStreamingCluster` for cluster-wide composition and orchestration
- `ClusterController` for control-plane metadata and rebalance decisions
- `BeepStreamingNode` for node-host lifecycle and assignment mirrors
- `EventStreamingCoordinator` for data-plane publish/consume execution

See [ArchitectureBoundaries.md](ArchitectureBoundaries.md) for the detailed ownership rules and current overlap hotspots.

---

## 2. Data Flow

### Publish Path

```
Application → EventEnvelope<T>
    → Serialize (IEventSerializer)
    → Producer Interceptors (Tenant → Schema → Correlation → W3C → ClaimCheck)
    → IBrokerAdapter.PublishAsync()
    → Storage Provider (append to partition)
    → Telemetry (counter + latency histogram)
```

### Consume Path

```
IBrokerAdapter.SubscribeAsync()
    → Consumer Interceptors (ClaimCheck rehydrate → Tenant validate → W3C extract)
    → Deserialize (IEventSerializer)
    → Idempotency Check
    → ManagedConsumer → WorkerPool → Handler
    → Ack/Nack → Retry Router (on failure)
    → Telemetry (counter + handler duration)
```

---

## 3. Extension Points

| Extension Point | Interface | Description |
|-----------------|-----------|-------------|
| Broker adapter | `IBrokerAdapter` | Custom message broker (Kafka, RabbitMQ, etc.) |
| Storage provider | `IStreamStorageProvider` | Custom durable storage |
| Serializer | `IEventSerializer` | Custom serialization (Protobuf, Avro, etc.) |
| Schema registry | `IEventSchemaRegistry` | Custom schema storage |
| Saga state store | `ISagaStateStore<T>` | Custom saga persistence |
| Outbox store | `IOutboxStore` | Custom outbox persistence |
| Payload store | `IPayloadStore` | Custom claim-check storage |
| Tenant registry | `ITenantRegistry` | Custom tenant management |
| Lag monitor | `IConsumerLagMonitor` | Custom lag reporting |

---

## 4. Configuration Architecture

```
.properties file → BeepStreamConfigFile → BeepStreamingOptions
                                        → BeepStreamClusterConfig
                                        → Storage provider selection
                                        → Topic definitions
                                        → Consumer configuration
```

Configuration is **text-based** (`.properties` format), similar to Apache Kafka. All settings are `key=value` pairs with `#` comments.

### 4.1 Canonical Runtime Bootstrap

For host-integrated single-node startup, the canonical flow is:

```csharp
IConfiguration/env vars
  -> BeepStreamHostConfiguration.Create(...)
  -> BeepStreamConfigFile
  -> BeepStreamRuntimeFactory.Create(...)
  -> BeepStreamRuntime.Node
```

`BeepStreaming` remains the public convenience facade, while `BeepStreamHostConfiguration` plus `BeepStreamRuntimeFactory` is the shared host bootstrap path used by the repository's console and web hosts.

See [RuntimeBootstrap.md](RuntimeBootstrap.md) for the full guide and the decision rules between host bootstrap, config-file convenience startup, and the separate in-memory fast path.

### 4.2 Top-Level Contract Taxonomy

These labels describe ownership intent, not C# visibility. Several operational support types remain public because hosts and provider packages must call them directly.

| Contract | Category | Why It Exists | Boundary Note |
|---|---|---|---|
| `BeepStreaming` | Public API | Primary caller-facing facade for node and cluster creation. | Keep this as the convenience surface; do not push host-specific assembly logic into callers. |
| `BeepStreamingOptions` | Public API | Caller-supplied option bag for single-node creation and named provider selection. | Stable external options surface, but not the canonical host normalization layer. |
| `IStreamEndpoint` | Public API | Narrow publish and stream contract for adapters and edge-facing integrations. | Prefer this over direct `EventStreamingCoordinator` dependencies when only broker access is needed. |
| `BeepStreamHostConfiguration` | Operational support | Normalizes host configuration dialects into engine keys. | Host/bootstrap helper, not a general messaging abstraction. |
| `BeepStreamConfigFile` | Operational support | Shared configuration carrier, parser, merger, and typed projection source. | Supports both `.properties` startup and host-normalized bootstrap. |
| `BeepStreamRuntime` | Operational support | Bundles the fully built runtime pieces hosts register into DI. | Public for host composition, but not the primary application entry surface. |
| `BeepStreamRuntimeFactory` | Operational support | Canonical single-node runtime builder for host integration. | Should stay focused on runtime assembly, not domain orchestration semantics. |
| `IConsumerOffsetStore` | Runtime support | Unified contract for committed offset persistence across runtime and admin flows. | Shared runtime seam; durable offset behavior should stay behind this contract. |
| `IBeepStreamProviderFactory` | Internal composition | Provider-package seam for turning provider names into concrete stores and services. | Extension point for provider packages, not routine application code. |

The practical rule for later phases is:

- public API types define how callers enter the platform
- operational support types define how hosts configure and compose it
- runtime support types define shared execution seams used by multiple subsystems
- internal composition types exist to keep provider and assembly wiring out of the caller-facing surface

---

## 5. Project Structure

```
Beep.StreamingEvents/
├── BeepStreaming.cs              # Factory methods
├── BeepStreamingOptions.cs       # Options DTO
├── BeepStreamConfigFile.cs       # .properties config parser
├── Coordinator/                  # EventStreamingCoordinator (10 partials + extensions)
├── Providers/                    # Provider implementations by family
│   ├── InMemory/                 #   In-memory provider implementations
│   │   ├── Stores/               #     Per-concern store classes
│   │   └── ...                   #     Broker adapter, leader election, etc.
│   ├── File/                     #   File-based storage provider
│   ├── SQLite/                   #   SQLite storage provider
│   ├── LiteDB/                   #   LiteDB storage provider
│   ├── Redis/                    #   (planned) Redis stores
│   ├── SqlServer/                #   (planned) SQL Server stores
│   └── PostgreSql/               #   (planned) PostgreSQL stores
├── InMemory/                     # (deprecated — compatibility shims forwarding to Providers/InMemory)
├── Storage/                      # StorageBackedBrokerAdapter (provider-agnostic bridge)
├── Interceptors/                 # Producer/consumer interceptors + linter
├── Pipeline/                     # ManagedConsumer, WorkerPool, Backpressure
├── Reactive/                     # IReactiveEventStream, ReactiveStreamBridge
├── Sagas/                        # SagaOrchestrator
├── Replay/                       # StreamReplayCoordinator
├── Telemetry/                    # StreamTelemetryInstrumentation
├── Sentinel/                     # Guardrail checks (ClaimCheckSentinel)
├── Adapters/                     # Cross-provider adapters
│   ├── Edge/                     #   gRPC, edge stream adapters
│   ├── Federation/               #   Federated broker adapters
│   └── Tenant/                   #   Tenant-aware adapters
├── Engine/                       # Cluster infrastructure
├── Examples/                     # Running code examples
├── Docs/                         # Markdown reference guides
└── Help/                         # HTML documentation site
```

### Documentation Layout

The repository currently exposes documentation in two places:

- `Docs/` contains the markdown reference guides used for repository-oriented reading and code review.
- `Help/` contains the browsable HTML documentation site.

If both are kept, changes should update both surfaces together so links and content do not drift.

---

## 5.1 Adapter and Interceptor Split (Sync With Plans)

To keep docs aligned with `Inmemoryplan` phase docs:

- **Provider-bound adapters**
  - Location: `Providers/{Provider}/Adapters`
  - Scope: adapter code tied to one backend/provider implementation.

- **Cross-provider adapters**
  - Location: `Adapters/`
    - `Adapters/Edge`
    - `Adapters/Federation`
    - `Adapters/Tenant`
  - Scope: integration wrappers independent of storage provider.

- **Interceptors**
  - Location: `Interceptors/`
  - Scope: pipeline middleware concerns (schema checks, claim-check, tenant isolation, context propagation, circuit-breaker) that apply across providers.
  - Rule: interceptor code must not own provider persistence mechanics.

This split keeps provider mechanics, cross-provider integration, and middleware policy concerns separated and reviewable.

### 5.2 Models and Infrastructure Boundary

Phase 01 uses the following placement rule for the current `Models/` and `Infrastructure/` folders.

| Folder | Owns | Allowed Residents | Does Not Own | Current Notes |
|---|---|---|---|---|
| `Models/` | Stable semantic data carriers shared across runtime, admin, CLI, and tooling. | POCOs, enums, option objects, import/export document shapes, and lightweight mapping helpers that stay inside the model boundary. | Host/environment resolution, DI wiring, thread coordination, provider-specific clients, direct persistence mechanics, and service orchestration. | `RetentionPolicy` and `TierConfig` fit this boundary. `TopicDefinitionFile` is a tolerated import/export model, but its file-aware helpers are a boundary exception and should not become the general pattern for new model types. |
| `Infrastructure/` | Concrete operational implementations of contracts defined elsewhere. | In-memory or low-level operational stores, adapter-style helpers, and implementation details tied to security, audit, or operational persistence concerns. | Canonical runtime bootstrap, semantic DTO ownership, policy-heavy orchestration, and feature-domain models. | `Infrastructure/Audit/*` fits because those classes implement admin/security store contracts. If more concern families appear, split by concern instead of turning `Infrastructure/` into a miscellaneous bucket. |

Additional placement rules:

- If a type is passed around as descriptive state without owning execution dependencies, it belongs in `Models/`.
- If a type owns concrete state management, locking, hashing, filesystem, or persistence behavior behind an interface, it belongs in `Infrastructure/` or a provider-specific folder.
- Root public API types should not be hidden in `Models/` accidentally. `SubscriptionOptions` is currently a semantic type stored under `Models/` but exposed from the root namespace, so future cleanup should either promote it to the root or align the namespace with the folder.
- `Models/` may contain import/export document helpers, but once a type starts orchestrating file discovery, environment lookup, or host bootstrap it should move to `Config/` or another operational layer.

---

## 6. Provider Model

Beep Streaming separates **feature orchestration** from **provider persistence**. Each concern (storage, idempotency, DLQ, outbox, checkpoints, saga state, leader election) can be backed by a different provider.

### Provider Families

| Provider | Location | Profile |
|----------|----------|---------|
| InMemory | `Providers/InMemory/` | Dev, testing, single-process ephemeral |
| File | `Providers/File/` | Production, high-throughput append-only logs |
| SQLite | `Providers/SQLite/` | Production, moderate volumes, SQL queryable |
| LiteDB | `Providers/LiteDB/` | Desktop, embedded, edge |
| Redis | `Providers/Redis/` | (planned) Distributed fast state |
| SQL Server | `Providers/SqlServer/` | (planned) Durable relational |
| PostgreSQL | `Providers/PostgreSql/` | (planned) Durable relational |

### Ownership Rules

- `Providers/*` — persistence/backend mechanics only.
- `Coordinator/*` — orchestration, lifecycle, routing, behavior.
- `Pipeline/*` — execution pipelines, retries, dispatch queues.
- `Replay/*`, `Sagas/*`, `Telemetry/*` — feature-specific runtime behavior.
- `Adapters/Edge|Federation|Tenant` — cross-provider integration wrappers.
- `Interceptors/*` — provider-agnostic middleware policies.

Feature modules depend on abstractions (`IIdempotencyStore`, `IOutboxStore`, etc.) — never on concrete provider classes.

---

## 7. Deployment Modes

| Mode | Description | Factory Method |
|------|-------------|----------------|
| **In-Memory** | Volatile, development | `CreateInMemory()` |
| **Storage-Backed** | Durable, single node using the shared runtime bootstrap | `CreateWithStorage()` |
| **From Config** | Auto-detected from .properties; becomes tier-capable when storage or tiering is configured | `CreateFromConfig()` |
| **Cluster** | Multi-node, replicated | `CreateCluster()` |

Single-node durable startup now converges on the same runtime assembly path: code-first `CreateWithStorage(...)`,
host bootstraps, and tier-enabled `CreateFromConfig(...)` all use the shared runtime builder, while `CreateInMemory(...)`
remains the deliberately separate lightweight broker-only mode.

---

## 8. Target Frameworks

The library targets:
- .NET 8.0
- .NET 9.0
- .NET 10.0

All APIs use modern C# features (init properties, records, IAsyncEnumerable, Channel\<T\>).

---

## 8. Related Documentation

- [GettingStarted.md](GettingStarted.md) — Quick start
- [ConfigurationReference.md](ConfigurationReference.md) — All configuration properties
- [ArchitectureBoundaries.md](ArchitectureBoundaries.md) — Ownership rules for cluster, controller, node, and coordinator
- [StorageProviders.md](StorageProviders.md) — Storage providers
- [InterceptorsGuide.md](InterceptorsGuide.md) — Interceptor middleware
- [PipelineGuide.md](PipelineGuide.md) — Consumer pipeline
- [ReactiveStreaming.md](ReactiveStreaming.md) — Reactive operators
- [SagasGuide.md](SagasGuide.md) — Saga orchestration
- [ReplayGuide.md](ReplayGuide.md) — Event replay
- [TelemetryGuide.md](TelemetryGuide.md) — Telemetry
- [ClusterOperations.md](ClusterOperations.md) — Cluster management
