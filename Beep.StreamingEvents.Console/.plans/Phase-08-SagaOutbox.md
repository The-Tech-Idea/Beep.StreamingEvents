# Phase 8 — Saga & Outbox Management

**Goal**: Inspect, cancel, retry, and monitor long-running sagas and pending outbox messages
from the CLI. Both patterns are critical for distributed consistency in the streaming platform.

**Estimated effort**: 3 days  
**Prerequisite**: Phase 2, Phase 3. `ISagaStateStore` and `IOutboxStore` implementations
must be registered in DI.

---

## Command Tree

### Saga

```
beep-stream saga list     [--status <Running|Failed|Completed|Suspended>]
beep-stream saga describe <sagaId>
beep-stream saga cancel   <sagaId>  [--confirm]
beep-stream saga retry    <sagaId>
beep-stream saga watch    [--type <sagaType>]    Live incoming sagas
beep-stream saga stats                           Counts by type + status
```

### Outbox

```
beep-stream outbox pending  [--limit <n>]          Unprocessed messages
beep-stream outbox dispatch [--limit <n>]          Force dispatch of pending entries
beep-stream outbox abandon  <outboxId>  [--confirm] Mark entry as permanently failed
beep-stream outbox stats                            Counts, age distribution, throughput
```

REPL aliases: `saga list`, `saga retry <id>`, `outbox pending`, etc.

---

## Saga Command Details

### `saga list`

```
Active Sagas  (23 total)

┌──────────────────────────────────────┬─────────────────────┬──────────────┬──────────────────────┬──────────────────────┐
│ Saga ID                              │ Type                │ Status       │ Started              │ Last Event           │
├──────────────────────────────────────┼─────────────────────┼──────────────┼──────────────────────┼──────────────────────┤
│ saga-0a1b2c3d-...                    │ OrderFulfillment    │ ● Running    │ 2026-03-24 13:00 UTC │ 2026-03-24 13:42 UTC │
│ saga-dead1234-...                    │ OrderFulfillment    │ ✗ Failed     │ 2026-03-24 11:00 UTC │ 2026-03-24 13:41 UTC │
│ saga-comp4567-...                    │ PaymentProcessing   │ ✓ Completed  │ 2026-03-24 09:00 UTC │ 2026-03-24 09:05 UTC │
│ saga-susp890a-...                    │ ShipmentTracking    │ ⏸ Suspended  │ 2026-03-24 08:00 UTC │ 2026-03-24 08:30 UTC │
└──────────────────────────────────────┴─────────────────────┴──────────────┴──────────────────────┴──────────────────────┘
```

With `--status Failed` shows only failed sagas.

### `saga describe <sagaId>`

```
Saga: saga-dead1234-...
  Type           : OrderFulfillment
  Status         : ✗ Failed
  Correlation ID : order-abc-123
  Started At     : 2026-03-24 11:00:00 UTC
  Last Updated   : 2026-03-24 13:41:22 UTC
  Retry Count    : 3

State Data
  { "orderId": "abc-123", "step": "PaymentCapture", "amount": 99.99, "retries": 3 }

Event History
┌─────┬─────────────────────┬─────────────────────┬───────────────────────────────────────────┐
│  #  │ Timestamp           │ Event               │ Notes                                     │
├─────┼─────────────────────┼─────────────────────┼───────────────────────────────────────────┤
│  1  │ 11:00:00 UTC        │ OrderCreated        │ Initial trigger                           │
│  2  │ 11:00:05 UTC        │ PaymentRequested    │ Awaiting gateway response                 │
│  3  │ 11:00:10 UTC        │ PaymentFailed       │ Gateway 503 — retry 1                     │
│  4  │ 11:00:40 UTC        │ PaymentFailed       │ Gateway 503 — retry 2                     │
│  5  │ 11:01:10 UTC        │ SagaFailed          │ Max retries exceeded                      │
└─────┴─────────────────────┴─────────────────────┴───────────────────────────────────────────┘
```

### `saga cancel <sagaId>`

Calls `ISagaStateStore.CancelAsync`. Sets status to `Cancelled`. Publishes a compensating event.

### `saga retry <sagaId>`

Resets the saga's `RetryCount`, clears `FailureReason`, sets status to `Running`,
and republishes the trigger event to re-enter the saga.

### `saga watch`

Live Spectre table of sagas being created, transitioning states, or completing.
Uses a poll loop (1 s interval) or event subscription if available.

```
Watching sagas  Ctrl-C to stop

→ saga-0a1b2c3d  OrderFulfillment   Running    step=ReserveInventory
→ saga-0a1b2c3e  PaymentProcessing  Completed  duration=4.2s
✗ saga-dead9999  OrderFulfillment   Failed     PaymentCapture max-retries
```

### `saga stats`

```
Saga Statistics

By Type
┌─────────────────────┬─────────┬───────────┬──────────┬───────────┬──────────────┐
│ Type                │ Running │ Completed │  Failed  │ Suspended │ Avg Duration │
├─────────────────────┼─────────┼───────────┼──────────┼───────────┼──────────────┤
│ OrderFulfillment    │    8    │    104    │    12    │     2     │  3m 20s      │
│ PaymentProcessing   │    3    │     89    │     5    │     0     │  4.1s        │
│ ShipmentTracking    │    5    │     45    │     2    │     1     │  2h 14m      │
└─────────────────────┴─────────┴───────────┴──────────┴───────────┴──────────────┘
```

---

## Outbox Command Details

### `outbox pending`

```
Pending Outbox Entries  (6)

┌──────────────────────────────────────┬─────────────────────────┬─────────────────────┬────────────────┐
│ Outbox ID                            │ Target Topic            │ Created             │ Attempt        │
├──────────────────────────────────────┼─────────────────────────┼─────────────────────┼────────────────┤
│ ob-0001                              │ payments.processed      │ 2026-03-24 13:41:00 │ 1              │
│ ob-0002                              │ notifications.sent      │ 2026-03-24 13:41:10 │ 2 ⚠            │
│ ob-0003                              │ notifications.sent      │ 2026-03-24 13:40:00 │ 4 ⚠⚠           │
└──────────────────────────────────────┴─────────────────────────┴─────────────────────┴────────────────┘
```

Colour: attempt > 2 = yellow, attempt > 5 = red.

### `outbox dispatch [--limit n]`

Forces immediate dispatch of pending outbox entries (bypasses the normal polling interval).  
Shows a progress bar; reports per-entry success/failure.

Output:
```
Dispatching 6 outbox entries...
  ████████████████████████ 6/6  finished

✓ Succeeded : 5
✗ Failed    : 1  (ob-0003 — target topic not found, moved to DLQ)
```

### `outbox abandon <outboxId>`

Marks the entry as `Abandoned` — will not be dispatched again.  
Requires `--confirm`.

### `outbox stats`

```
Outbox Statistics
  Total processed today : 1,204
  Failed + abandoned    :     3
  Average dispatch lag  :  280ms
  P99 dispatch lag      :  1.4s
  Currently pending     :     6
  Oldest pending entry  :  2026-03-24 13:40:00 UTC  (2m 5s ago)
```

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Commands/Saga/SagaListCommand.cs` | All sagas table |
| `Commands/Saga/SagaDescribeCommand.cs` | Detail + event history |
| `Commands/Saga/SagaCancelCommand.cs` | Cancel saga |
| `Commands/Saga/SagaRetryCommand.cs` | Reset + re-trigger |
| `Commands/Saga/SagaWatchCommand.cs` | Live incoming sagas |
| `Commands/Saga/SagaStatsCommand.cs` | Counts by type + status |
| `Commands/Outbox/OutboxPendingCommand.cs` | Pending entries table |
| `Commands/Outbox/OutboxDispatchCommand.cs` | Force dispatch w/ progress |
| `Commands/Outbox/OutboxAbandonCommand.cs` | Mark abandoned |
| `Commands/Outbox/OutboxStatsCommand.cs` | Throughput + lag stats |
| `Rendering/SagaEventHistoryRenderer.cs` | Event history table |
| `Rendering/OutboxProgressRenderer.cs` | Dispatch progress |

---

## Deliverables Checklist

- [ ] `Commands/Saga/` — 6 command classes
- [ ] `Commands/Outbox/` — 4 command classes
- [ ] `Rendering/SagaEventHistoryRenderer.cs`
- [ ] `Rendering/OutboxProgressRenderer.cs`
- [ ] All 10 commands registered (`saga` + `outbox` branches)

---

## Acceptance Criteria

1. `beep-stream saga list` shows all sagas; `--status Failed` narrows to failed only.
2. `beep-stream saga describe <id>` shows event history table.
3. `beep-stream saga retry <failedId>` resets retry count and re-enters the saga.
4. `beep-stream outbox pending` lists pending entries with attempt colouring.
5. `beep-stream outbox dispatch` dispatches all pending entries and exits 0.
6. `beep-stream outbox stats` prints dispatch lag percentiles.
