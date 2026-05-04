# Phase 04: Sagas

**Feature Area:** Saga Orchestration, Compensation, Timeouts
**Status:** Planning
**Last Updated:** 2026-05-02

---

## Overview

The saga orchestration system provides distributed transaction management through compensating transactions. It sequences steps, persists state between steps, and triggers compensation on failure or timeout.

### Key Components
- `SagaOrchestrator<TState>` (generic saga state machine)
- `SagaStep<TState, TEvent>` (step definition with handler and compensation)
- `SagaInstance<TState>` (runtime saga state)
- `ISagaStateStore<TState>` (persistence interface)
- Correlation ID routing and optimistic concurrency

---

## Todo Tracker

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Review SagaOrchestrator event routing and step execution | Done | - | - | Well-structured with retry logic |
| 2 | Persist correlation index to saga state store | TODO | Critical | - | P6-03 G-1/G-6: lost on restart |
| 3 | Rebuild correlation index on startup from state store | TODO | Critical | Task 2 | Scan Running/WaitingForReply sagas |
| 4 | Add per-step timeout deadlines | TODO | High | - | P6-03 G-7: currently global only |
| 5 | Implement self-scheduling timeout monitor | TODO | High | - | P6-03 G-3: host must call externally |
| 6 | Add saga event replay for recovery | TODO | Medium | Task 2 | Rebuild state from event log |
| 7 | Implement saga state snapshots | TODO | Medium | - | Periodic state snapshots for faster recovery |
| 8 | Add saga metrics (started, completed, compensated, failed) | TODO | Low | Phase 07 | Instrument saga lifecycle |
| 9 | Add saga timeout alerting | TODO | Medium | Phase 10 | Webhook/email on timeout |
| 10 | Implement saga step retry with configurable policy | TODO | Medium | - | Per-step retry vs compensation decision |
| 11 | Add integration tests for saga lifecycle | TODO | High | - | Start, handle events, complete, compensate |
| 12 | Add integration tests for saga recovery | TODO | High | Task 2, Task 3 | Restart and rebuild correlation index |
| 13 | Add integration tests for timeout scenarios | TODO | Medium | Task 4, Task 5 | Per-step and global timeouts |
| 14 | Document saga orchestration guide | TODO | Low | - | Step definition, compensation patterns |

---

## Known Issues

| ID | Severity | Description | Location |
|---|---|---|---|
| P6-03 G-1 | Critical | _correlationIndex in-memory only; lost on restart | SagaOrchestrator.cs:32 |
| P6-03 G-3 | Critical | TimeoutCheckAsync has no self-scheduling loop | SagaOrchestrator.cs:283 |
| P6-03 G-6 | Critical | Replies after restart cannot be routed | SagaOrchestrator.cs:29 |
| P6-03 G-7 | High | Timeout is global; no per-step deadline | SagaOrchestrator.cs:286 |

---

## Architecture Notes

- Generic saga: SagaOrchestrator<TState> where TState : ISagaState, new()
- Steps defined as SagaStep<TState, object> with Handle and Compensate delegates
- Correlation index: ConcurrentDictionary<string, string> (correlationId -> sagaId)
- Optimistic concurrency with SagaConcurrencyException and retry (max 3 retries)
- Compensation walks completed steps in reverse order
- Timeout sweep: ListTimedOutAsync scans for LastUpdatedAt < before
- Background monitor: StartTimeoutMonitorAsync runs periodic TimeoutCheckAsync

---

## Acceptance Criteria

- [ ] Correlation index persisted and rebuilt on restart
- [ ] Per-step timeout deadlines configurable
- [ ] Self-scheduling timeout monitor runs automatically
- [ ] Saga event replay for recovery implemented
- [ ] Saga metrics emitted through OpenTelemetry
- [ ] Integration tests for lifecycle, recovery, and timeouts
- [ ] Saga orchestration guide published
