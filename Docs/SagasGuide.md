# Beep Streaming — Sagas Guide

## Overview

The saga subsystem provides long-running, multi-step transaction orchestration with automatic compensation on failure or timeout. It follows the **orchestrator-based saga pattern** where a central `SagaOrchestrator<TState>` coordinates the saga by publishing commands to downstream services and waiting for reply events.

---

## 1. Concepts

| Term | Description |
|------|-------------|
| **Saga** | A sequence of steps that together represent a distributed transaction |
| **Step** | One unit of work: handle a reply event, advance state |
| **Compensation** | Undo logic for a step, executed during rollback |
| **State** | Domain-specific data accumulated across steps |
| **Saga Instance** | A running saga execution with status, step index, and state |

### Lifecycle States

```
NotStarted → Running → WaitingForReply → Completed
                ↓              ↓
          Compensating     TimedOut
                ↓              ↓
          Compensated       Failed
```

---

## 2. Defining Saga Steps

Each step declares:
- **StepName**: Unique identifier for idempotency
- **Handle**: Async function that receives the reply event and updates state
- **Compensate**: Optional undo function for rollback
- **ExpectedReplyTopic**: Topic to listen for the reply
- **ExpectedReplyType**: CLR type name of the reply event
- **TimeoutAfter**: Max time to wait for the reply

```csharp
var steps = new List<SagaStep<OrderState, object>>
{
    new SagaStep<OrderState, object>
    {
        StepName = "ReserveInventory",
        ExpectedReplyTopic = "inventory.order.reserved.v1",
        ExpectedReplyType = typeof(InventoryReservedEvent).FullName!,
        TimeoutAfter = TimeSpan.FromSeconds(30),
        Handle = async (state, evt, ct) =>
        {
            var reserved = (InventoryReservedEvent)evt;
            state.InventoryReserved = true;
            return state;
        },
        Compensate = async (state, ct) =>
        {
            // Release inventory reservation
            await ReleaseInventoryAsync(state.OrderId, ct);
        }
    },
    // ... additional steps
};
```

---

## 3. Creating and Starting a Saga

```csharp
// Create using the coordinator extension
var stateStore = new InMemorySagaStateStore<OrderState>();
var saga = coordinator.CreateSaga(steps, stateStore);

// Start — publishes the initial command
var instance = await saga.StartAsync(
    sagaId: "order-saga-001",
    correlationId: "corr-abc",
    commandTopic: "inventory.order.reserve.v1",
    initialCommand: new ReserveInventoryCommand("ORD-123", Quantity: 5));
```

---

## 4. Handling Reply Events

When downstream services publish reply events:

```csharp
// Route the reply to the saga by correlation ID
await saga.HandleEventAsync(correlationId, replyEvent);
```

The orchestrator:
1. Looks up the saga instance by correlation ID
2. Matches the event type to the current expected step
3. Calls the step's `Handle` delegate
4. Advances `CurrentStepIndex`
5. Transitions to `Completed` when all steps are done

---

## 5. Compensation (Rollback)

When a step fails or times out, the orchestrator runs compensation in reverse order:

```
Step 3 fails → Compensate Step 2 → Compensate Step 1 → Status = Compensated
```

Compensation is automatic — define `Compensate` on each step that needs undo logic.

---

## 6. Saga State Store

The `ISagaStateStore<TState>` persists saga instances with optimistic concurrency:

```csharp
public interface ISagaStateStore<TState>
{
    Task<SagaInstance<TState>?> LoadAsync(string sagaId, CancellationToken ct);
    Task SaveAsync(SagaInstance<TState> instance, long expectedVersion, CancellationToken ct);
    Task<IReadOnlyList<SagaInstance<TState>>> QueryByStatusAsync(SagaStatus status, CancellationToken ct);
}
```

Built-in: `InMemorySagaStateStore<TState>`. For production, implement against your database.

---

## 7. Idempotency

- Each completed step name is tracked in `CompletedStepNames`
- Duplicate reply events for already-completed steps are silently skipped
- `Version` field enables optimistic concurrency (up to 3 retries on `SagaConcurrencyException`)

---

## 8. Configuration

```properties
# Saga-related settings (in .properties file)
saga.timeout.sweep.interval=10s
saga.max.concurrent=100
saga.state.store=inmemory
```

---

## 9. Related Examples

- `SagaExample.cs` — Full order fulfillment saga with 3 steps and compensation

## 10. Related Documentation

- [PipelineGuide.md](PipelineGuide.md) — Consumer pipeline
- [ReplayGuide.md](ReplayGuide.md) — Event replay
