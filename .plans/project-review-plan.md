# Beep.StreamingEvents - Project Review & Plan

**Date:** 2026-05-02
**Project:** TheTechIdea.Beep.StreamingEvents
**Target Frameworks:** .NET 9.0, .NET 10.0
**License:** MIT

---

## 1. Executive Summary

Beep.StreamingEvents is a comprehensive, Kafka-inspired event streaming library for .NET. It provides a full-featured streaming platform with pluggable storage providers, multi-node clustering, connector frameworks, saga orchestration, message scheduling, tiered storage, rate limiting, telemetry, and a query language (BeepQL). The codebase is well-structured with clear separation of concerns using partial classes, interfaces, and dependency injection patterns.

---

## 2. Architecture Overview

### 2.1 Core Layers

The library follows a layered architecture:

- **API/Factory Layer**: BeepStreaming (static factory), BeepStreamRuntimeFactory (DI-friendly), BeepStreamConfigFile (.properties parser)
- **Coordinator Layer**: EventStreamingCoordinator split into 11 partial files by concern (Producer, Consumer, Lifecycle, Health, Admin, Subscriptions, Leadership, Rollout, Transaction, Extensions)
- **Broker Layer**: IBrokerAdapter with InMemoryBrokerAdapter and StorageBackedBrokerAdapter implementations
- **Storage Layer**: IStreamStorageProvider with FileBasedStorageProvider, TieredReadRouter decorator, and blob object store abstractions
- **Cross-Cutting Services**: Connectors, Sagas, Scheduling, RateLimiting, Telemetry, BeepQL, and various background services

### 2.2 Provider Architecture

The library uses a pluggable provider model with 16+ concern areas:
- storage, checkpoint, idempotency, dlq, outbox, dlq.reprocessor
- leader.election, event.store, payload.store, saga.store
- offset.seeker, schema.registry, lock, lag.monitor
- tenant.registry, snapshot.store

Provider factories self-register via `[ModuleInitializer]` and are resolved by name through `BeepStreaming.RegisterProviderFactory()`.

**Built-in providers:** memory, file
**Planned providers:** redis, sqlserver, postgres

---

## 3. Component Analysis

### 3.1 EventStreamingCoordinator

**Implements:** IStreamEndpoint, IBrokerAdminClient, ISubscriptionAdminService, IStreamRuntimeReadModel, IStreamNodeCoordinator, IStreamTopicBootstrapRuntime, IDisposable

**Key features:**
- Interceptor pipeline (producer/consumer chains)
- Schema validation gate
- Outbox pattern for exactly-once publish
- Message scheduling integration
- SLO profile registration
- Leader election integration

### 3.2 Storage Layer

**Key features:**
- Storage-backed broker with real-time notification channels
- Topic auto-discovery on connect
- Subscription-type routing (Exclusive, Shared, Failover, KeyShared)
- Tiered storage (Hot -> Warm -> Cold -> Archive)
- Segment-based tier migration
- Blob object store abstraction

### 3.3 Connector Framework

**Key features:**
- Kafka Connect-style source/sink pattern
- Type registration (generic + attribute-based discovery)
- Background pump with batching and exponential backoff
- Offset commit/resume for sink connectors
- Partition-aware routing for source connectors
- Health reporting with degradation tracking

**Built-in connectors:** HttpWebhookSink, HttpPollSource, FileSystemSource, FileSystemSink

### 3.4 Saga Orchestration

**Key features:**
- Generic saga state machine (SagaOrchestrator<TState>)
- Step-based execution with compensation
- Optimistic concurrency with retry
- Correlation ID routing
- Timeout monitoring with background sweep
- Idempotent step completion tracking

### 3.5 Message Scheduling

**Key features:**
- In-memory scheduler with persistence to internal topic
- Scheduled and delayed delivery
- Status tracking (Pending -> Delivered/Failed/Cancelled)
- Background delivery loop with configurable tick interval

### 3.6 Rate Limiting & Quotas

**Key features:**
- Token bucket rate limiter
- Per-tenant quota tracking (topics, storage, MPS, consumer groups)
- Soft/hard/report enforcement modes
- Sliding window message rate estimation

### 3.7 Telemetry

**Key features:**
- OpenTelemetry via System.Diagnostics (no external packages)
- ActivitySource for distributed tracing
- Meter for metrics (counters, histograms, observable gauges)
- Consumer lag gauge integration
- End-to-end latency tracking

### 3.8 BeepQL

**Key features:**
- Pull (snapshot) and Push (continuous) query modes
- Execution plan with cost estimation
- Materialized view adapter for typed views
- Query result with column/row model

### 3.9 Configuration

**Key features:**
- Kafka-style .properties file parsing
- Duration parsing (ms, s, m, h, d suffixes)
- Typed getters/setters
- Bidirectional conversion (config <-> typed objects)
- Config merging
- Validation with issue reporting

### 3.10 Services

Background services include: RetentionEnforcement, StorageBackup, StorageRestore, StorageMigration, TierMigration, TenantLifecycle, SchemaValidator, WebhookAlertChannel, WatchdogAlertBridge

---

## 4. Known Issues & Gaps (from inline documentation)

### 4.1 Critical

| ID | Component | Issue |
|---|---|---|
| P6-03 G-1 | SagaOrchestrator | _correlationIndex is in-memory only; lost on restart |
| P6-03 G-3 | SagaOrchestrator | TimeoutCheckAsync has no self-scheduling loop |
| P6-03 G-6 | SagaOrchestrator | Replies after restart cannot be routed without rebuilding index |
| P6-03 G-7 | SagaOrchestrator | Timeout is global; no per-step deadline |

### 4.2 High

| ID | Component | Issue |
|---|---|---|
| R3-P5-01 P-31 | MessageSchedulerService | On restart all pending messages are lost |
| R3-P5-04 G-4 | MessageSchedulerService | Delivery status in memory only; persisted record retains Pending |
| R3-P5-04 G-5 | QuotaEnforcementService | No interceptor calls CheckPublish/CheckTopicCreation at runtime |
| P7-01 G-2 | ConnectorManager | No auto-restart from Failed state |
| P7-01 G-5 | ConnectorManager | No OTel bridge for connector metrics |

### 4.3 Medium

| ID | Component | Issue |
|---|---|---|
| P7-01 G-3 | ConnectorManager | Sink connectors read partition 0 only |
| P7-01 G-4 | ConnectorManager | TasksMax config ignored; single task always |

---

## 5. Dependencies

### 5.1 External Packages
- Grpc.Net.Client 2.76.0
- Microsoft.IdentityModel.Protocols.OpenIdConnect 8.17.0
- System.IdentityModel.Tokens.Jwt 8.17.0
- YamlDotNet 15.3.0

### 5.2 Internal Project References
- BeepDM/DataManagementEngineStandard
- BeepDM/DataManagementModelsStandard

---

## 6. Code Quality Assessment

### 6.1 Strengths
- Excellent separation of concerns via partial classes
- Comprehensive provider model with self-registration
- Strong typing with generic constraints
- Good XML documentation and inline remarks
- Thread-safe patterns (ConcurrentDictionary, Interlocked, lock)
- Cancellation token propagation throughout
- Configurable via .properties files
- OpenTelemetry ready with no external dependencies
- Interceptor pipeline for extensibility
- Outbox pattern for exactly-once semantics

### 6.2 Areas for Improvement
- Recovery gaps in saga correlation and message scheduler
- Quota enforcement not wired into pipeline
- Connector multi-partition support incomplete
- Best-effort persistence swallows errors silently
- Planned providers (Redis, SQL Server, PostgreSQL) not implemented

---

## 7. Recommendations

### 7.1 Immediate (P0)
1. **Saga Correlation Recovery**: Persist correlation index or rebuild on startup
2. **Message Scheduler Recovery**: Implement WAL replay from `__scheduled_{topic}`
3. **Quota Enforcement Pipeline**: Wire QuotaEnforcementService into interceptor chains

### 7.2 Short-term (P1)
4. **Connector Multi-Partition**: Extend sink connectors to fan-out across all partitions
5. **Connector OTel Bridge**: Emit connector metrics through StreamTelemetryInstrumentation
6. **Connector TasksMax**: Implement multi-task support or remove config option
7. **Scheduler Status Persistence**: Write tombstone records for delivered/failed status

### 7.3 Medium-term (P2)
8. **Per-Step Saga Timeouts**: Add configurable deadlines per saga step
9. **Provider Implementations**: Build Redis, SQL Server, PostgreSQL provider packages
10. **BeepQL Parser**: Impleme
