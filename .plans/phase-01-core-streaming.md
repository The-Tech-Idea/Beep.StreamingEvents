# Phase 01: Core Streaming

**Feature Area:** Coordinator, Broker, Producer/Consumer, Interceptors
**Status:** Planning
**Last Updated:** 2026-05-02

---

## Overview

The core streaming layer provides the fundamental publish/consume pipeline through `EventStreamingCoordinator`, broker adapters, and the interceptor pipeline system. This is the heart of the streaming engine.

### Key Components
- `EventStreamingCoordinator` (11 partial files)
- `IBrokerAdapter` / `InMemoryBrokerAdapter` / `StorageBackedBrokerAdapter`
- Producer/Consumer interceptor chains
- Subscription management (Exclusive, Shared, Failover, KeyShared)
- Leader election integration
- Outbox pattern for exactly-once publish

---

## Todo Tracker

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Review coordinator partial file organization | Done | - | - | 11 partials well-separated by concern |
| 2 | Audit producer publish path (schema validation, interceptors, broker) | TODO | Medium | - | Schema validation currently permissive |
| 3 | Audit consumer consume path (idempotency, retries, DLQ, commit) | TODO | Medium | - | Delegates to StreamConsumerRuntime |
| 4 | Wire QuotaEnforcementService into producer interceptor chain | TODO | High | Phase 06 | R3-P5-04 G-5 gap |
| 5 | Implement schema registry compatibility enforcement | TODO | Medium | Phase 09 | Currently always returns compatible |
| 6 | Add publish latency metrics to producer chain | TODO | Low | Phase 07 | Use StreamTelemetryInstrumentation.PublishLatency |
| 7 | Add handler duration metrics to consumer chain | TODO | Low | Phase 07 | Use StreamTelemetryInstrumentation.HandlerDuration |
| 8 | Implement end-to-end latency tracking | TODO | Low | Phase 07 | Producer timestamp to consumer handler start |
| 9 | Review subscription routing logic (Exclusive/Shared/Failover/KeyShared) | TODO | Medium | - | Verify SubscriptionRoutingRules correctness |
| 10 | Add integration tests for coordinator lifecycle | TODO | High | - | Start/stop/dispose edge cases |
| 11 | Add integration tests for interceptor pipeline | TODO | Medium | - | Before/after ordering, mutation, short-circuit |
| 12 | Document interceptor extension points | TODO | Low | - | For consumer plugin development |

---

## Known Issues

| ID | Severity | Description | Location |
|---|---|---|---|
| R3-P5-04 G-5 | High | QuotaEnforcementService not wired into pipeline | QuotaEnforcementService.cs:15 |
| N/A | Medium | Schema validation always permissive when registry unavailable | EventStreamingCoordinator.Producer.cs:196 |

---

## Architecture Notes

- Coordinator implements 7 interfaces: IStreamEndpoint, IBrokerAdminClient, ISubscriptionAdminService, IStreamRuntimeReadModel, IStreamNodeCoordinator, IStreamTopicBootstrapRuntime, IDisposable
- Partial files: .cs (main), .Producer.cs, .Consumer.cs, .Lifecycle.cs, .Health.cs, .Admin.cs, .Subscriptions.cs, .Leadership.cs, .Rollout.cs, .Transaction.cs, .Extensions.cs
- Broker adapter abstraction allows swapping between in-memory and storage-backed implementations
- Interceptor chains built via StreamPipelineBuilder before StartAsync

---

## Acceptance Criteria

- [ ] All producer/consumer paths instrumented with telemetry
- [ ] Quota enforcement active in publish path
- [ ] Schema validation enforced when registry available
- [ ] Integration tests covering lifecycle and interceptor pipeline
- [ ] Documentation for interceptor extension points
