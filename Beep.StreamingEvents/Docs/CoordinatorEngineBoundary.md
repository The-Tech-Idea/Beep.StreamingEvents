# Coordinator / Engine Responsibility Boundary

This document describes which concerns belong to `EventStreamingCoordinator` (the
orchestration layer) versus the broker adapter engine layer, and clarifies the recent
refactors applied during Phase 06.

---

## Responsibility split

| Concern | Owner | Location |
|---------|-------|----------|
| Lifecycle state (`_running`, `_disposed`) | `EventStreamingCoordinator` | `Coordinator/EventStreamingCoordinator.Lifecycle.cs` |
| Lifecycle guard `ThrowIfNotRunning()` | `EventStreamingCoordinator` | `Coordinator/EventStreamingCoordinator.Lifecycle.cs` |
| Publish to broker | `EventStreamingCoordinator` | `Coordinator/EventStreamingCoordinator.Producer.cs` |
| Subscribe / unsubscribe | `EventStreamingCoordinator` | `Coordinator/EventStreamingCoordinator.Consumer.cs` |
| Schema validation | `EventStreamingCoordinator` | `Coordinator/EventStreamingCoordinator.Producer.cs` |
| Topic management (create/ensure) | `EventStreamingCoordinator` | `Coordinator/EventStreamingCoordinator.Lifecycle.cs` |
| Admin operations | `EventStreamingCoordinator` | `Coordinator/EventStreamingCoordinator.Admin.cs` |
| Observability / metrics | `EventStreamingCoordinator` | `Coordinator/EventStreamingCoordinator.Observability.cs` |
| Health probes | `EventStreamingCoordinator` | `Coordinator/EventStreamingCoordinator.Health.cs` |
| Leader election | `EventStreamingCoordinator` | `Coordinator/EventStreamingCoordinator.Leadership.cs` |
| Exactly-once transaction workflow | `EventStreamingCoordinator` | `Coordinator/EventStreamingCoordinator.Transaction.cs` |
| In-process transaction state machine | `InProcessStreamTransaction` | `Coordinator/InProcessStreamTransaction.cs` |
| Broker connection | `IBrokerAdapter` | Injected via `BeepStreamRuntimeServices` |
| Consumer group protocol offsets | `ConsumerGroupCoordinator` | `Engine/` |
| Partition assignment | `ConsumerGroupCoordinator` | `Engine/` |
| Application-level checkpoint | `StreamConsumerRuntime` | Root |
| Storage persistence | `IStreamStorageProvider` impls | `Providers/` |

---

## Phase 06 refactors

### `ThrowIfNotRunning` moved to Lifecycle partial

**Before:** Declared in `EventStreamingCoordinator.Producer.cs` (line 175), even though it
guards state that is owned by the lifecycle — `_running` and `_disposed`.

**After:** Moved to `EventStreamingCoordinator.Lifecycle.cs`, co-located with the lifecycle
fields it guards. Used unchanged by `Producer`, `Consumer`, and `Extensions` partials.

**Why:** Partial class members should live in the partial that owns the state they reference.
The lifecycle partial owns `_running` and `_disposed`; the guard belongs there.

---

### `InProcessStreamTransaction` extracted to its own file

**Before:** Declared as a `private sealed class` nested inside
`EventStreamingCoordinator.Transaction.cs`. This forced the test project to go through the
coordinator to verify transaction state machine behavior.

**After:** Moved to `Coordinator/InProcessStreamTransaction.cs` with `internal sealed class`
visibility. `EventStreamingCoordinator.Transaction.cs` retains only the factory method
`CreateTransaction()` which returns `new InProcessStreamTransaction()`.

**Why:**
1. Single-responsibility — the state machine has no dependency on any coordinator field.
2. Testability — `InProcessStreamTransaction` can be tested directly without instantiating a
   coordinator.
3. Clean Code rule — one class per file; no non-trivial nested classes.

---

## Invariant: partial files must own only the state they reference

Each coordinator partial should only declare and access state belonging to its concern.

| Partial | Fields it may access |
|---------|----------------------|
| `Lifecycle` | `_running`, `_disposed`, `_broker`, `_extensionsRuntime` |
| `Producer` | `_scheduler`, `_registry`, `_transactionalProducer` (read-only ref) |
| `Consumer` | `_subscriptions`, `_broker` |
| `Transaction` | `_transactionalProducer`, `_inflightTransactions` |
| `Health` | `_running`, `_broker` (read-only) |
| `Leadership` | `_leaderElection` |
| `Observability` | `_metrics`, `_consumerLagMonitor` |
| `Admin` | `_broker` |
| `Rollout` | `_broker`, `_registry` |

Cross-partial access to another partial's owning fields is a code smell that should prompt
extracting a helper or injecting a dependency.

---

## See also

- `ConsumerPositionContracts.md` — `IConsumerOffsetStore` vs `ICheckpointStore`
- `BeepStreamRuntimeServices.cs` — the DI container that wires coordinator dependencies
- `BeepStreamRuntimeFactory.cs` — builds and configures the full runtime graph
