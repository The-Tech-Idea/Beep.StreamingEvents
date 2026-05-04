# Phase 05: Scheduling

**Feature Area:** Message Scheduler, Delayed Delivery
**Status:** Planning
**Last Updated:** 2026-05-02

---

## Overview

The message scheduling system provides delayed and scheduled message delivery. Messages are persisted to an internal topic and delivered when their scheduled time is reached.

### Key Components
- `IMessageScheduler` interface
- `MessageSchedulerService` (in-memory with persistence)
- Scheduled message state machine (Pending -> Delivered/Failed/Cancelled)
- Background delivery loop with configurable tick interval
- Integration with EventStreamingCoordinator (PublishScheduledAsync, PublishDelayedAsync)

---

## Todo Tracker

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Review MessageSchedulerService delivery loop | Done | - | - | Simple polling with tick interval |
| 2 | Implement WAL replay on startup from __scheduled_{topic} | TODO | Critical | - | R3-P5-01 P-31: pending messages lost on restart |
| 3 | Persist delivery status updates (Delivered/Failed) | TODO | High | - | R3-P5-04 G-4: memory-only status |
| 4 | Write tombstone records for completed messages | TODO | High | Task 3 | Prevent WAL replay re-delivery |
| 5 | Add scheduler recovery integration tests | TODO | High | Task 2 | Restart and verify pending messages recovered |
| 6 | Add scheduler metrics (scheduled, delivered, failed, cancelled) | TODO | Low | Phase 07 | Instrument scheduler operations |
| 7 | Implement cron-based scheduling | TODO | Medium | - | Recurring scheduled messages |
| 8 | Add scheduled message priority support | TODO | Low | - | High-priority messages delivered first |
| 9 | Implement scheduler cluster coordination | TODO | Medium | Phase 01 | Avoid duplicate delivery across nodes |
| 10 | Add integration tests for scheduled delivery | TODO | High | - | Schedule, delay, cancel, deliver scenarios |
| 11 | Add integration tests for scheduler recovery | TODO | High | Task 2 | Restart and verify recovery |
| 12 | Document message scheduling guide | TODO | Low | - | ScheduleAsync, DelayAsync, CancelAsync usage |

---

## Known Issues

| ID | Severity | Description | Location |
|---|---|---|---|
| R3-P5-01 P-31 | Critical | Pending messages lost on restart; no WAL replay | MessageSchedulerService.cs:16 |
| R3-P5-04 G-4 | High | Delivery status in memory only; persisted record retains Pending | MessageSchedulerService.cs:21 |

---

## Architecture Notes

- In-memory ConcurrentDictionary<string, ScheduledMessage> for pending messages
- Persists to internal topic: __scheduled_{topic}
- Delivery loop polls every tickInterval (default 100ms)
- Status updates: Pending -> Delivered/Failed/Cancelled
- Headers added on delivery: x-scheduled-id, x-scheduled-at, x-delivered-at
- Best-effort persistence: errors swallowed, in-memory status is source of truth
- ScheduleId used as partition key for ordering

---

## Acceptance Criteria

- [ ] WAL replay recovers pending messages on restart
- [ ] Delivery status persisted (Delivered/Failed)
- [ ] Tombstone records prevent re-delivery on replay
- [ ] Scheduler metrics emitted through OpenTelemetry
- [ ] Integration tests for delivery and recovery scenarios
- [ ] Message scheduling guide published
