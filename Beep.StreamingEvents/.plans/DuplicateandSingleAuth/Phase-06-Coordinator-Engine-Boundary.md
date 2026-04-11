# Phase 06 — Coordinator / Engine Boundary

**Status:** Pending  
**Prerequisites:** Phase 04 complete (bootstrap clarity established)  
**Risk:** Low — `InProcessStreamTransaction` extraction is mechanical; no behavior changes

---

## Objective

Extract the nested `InProcessStreamTransaction` private class from `EventStreamingCoordinator.Transaction.cs` into its own file. Confirm and document the placement of `ThrowIfNotRunning()`. Produce a responsibility map distinguishing the Coordinator layer from the Engine layer.

---

## In scope

- Extract `InProcessStreamTransaction` to `Coordinator/InProcessStreamTransaction.cs`
- Confirm `ThrowIfNotRunning()` location; move to `Lifecycle.cs` if misplaced
- XML doc on `CoordinatorLeaderResource` and `ControllerResourceName` constants
- Responsibility map table in this doc

## Out of scope

- Moving responsibilities between Coordinator and Engine
- Changing the behavior of any existing class

---

## Target files

| Path | Change type | Risk |
|------|------------|------|
| `Beep.StreamingEvents/Coordinator/InProcessStreamTransaction.cs` | New file (extracted) | L |
| `Beep.StreamingEvents/Coordinator/EventStreamingCoordinator.Transaction.cs` | Refactor — remove nested class | L |
| `Beep.StreamingEvents/Coordinator/EventStreamingCoordinator.Lifecycle.cs` | Possible move of `ThrowIfNotRunning` | L |
| `Beep.StreamingEvents/Coordinator/EventStreamingCoordinator.Leadership.cs` | XML doc on const | L |
| `Beep.StreamingEvents/Engine/ClusterController.cs` | XML doc on const | L |

---

## Extracted class: `InProcessStreamTransaction.cs`

```csharp
namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// Minimal in-process <see cref="IStreamTransaction"/> implementation.
/// Used when the underlying broker adapter enforces transactional semantics independently
/// (e.g. <see cref="InMemoryBrokerAdapter"/>).
/// <para>
/// This class has no dependency on <see cref="EventStreamingCoordinator"/> fields.
/// It is created via <c>EventStreamingCoordinator.CreateTransaction()</c>.
/// </para>
/// </summary>
internal sealed class InProcessStreamTransaction : IStreamTransaction
{
    public string TransactionId { get; } = Guid.NewGuid().ToString("N");
    public TransactionState State { get; private set; } = TransactionState.Inactive;

    public Task BeginAsync(CancellationToken ct = default)
    {
        State = TransactionState.Active;
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken ct = default)
    {
        State = TransactionState.Committed;
        return Task.CompletedTask;
    }

    public Task AbortAsync(CancellationToken ct = default)
    {
        State = TransactionState.Aborted;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        if (State == TransactionState.Active)
            State = TransactionState.Aborted;
        return ValueTask.CompletedTask;
    }
}
```

`Transaction.cs` partial retains: `ExecuteInTransactionAsync`, `InitTransactionsAsync`, `AbortCurrentTransactionAsync`, `GetTransactionState`, `CreateTransaction()`, and `SafeAbortAsync`.

---

## Leadership resource constants — XML doc

### `EventStreamingCoordinator.Leadership.cs`

```xml
/// <summary>
/// Resource name used for per-coordinator leader election via <see cref="ILeaderElection"/>.
/// Each <see cref="EventStreamingCoordinator"/> instance competes for this resource
/// within its node; it is distinct from <see cref="ClusterController.ControllerResourceName"/>
/// which is used for cluster-wide controller election.
/// </summary>
private const string CoordinatorLeaderResource = "BeepEventStreamingCoordinator";
```

### `Engine/ClusterController.cs`

```xml
/// <summary>
/// Resource name used for cluster-wide controller leader election via <see cref="ILeaderElection"/>.
/// Only one <see cref="ClusterController"/> per cluster holds this lease at any time.
/// This is intentionally different from <c>EventStreamingCoordinator.CoordinatorLeaderResource</c>
/// which is per-node coordinator leadership.
/// </summary>
private const string ControllerResourceName = "BeepClusterController";
```

---

## `ThrowIfNotRunning` placement verification

During implementation, run:
```bash
grep -rn "ThrowIfNotRunning" --include="*.cs" Beep.StreamingEvents/Coordinator/
```

Expected: declared in `EventStreamingCoordinator.Lifecycle.cs` (lifecycle guard belongs in lifecycle partial).  
If found elsewhere: move declaration to `Lifecycle.cs`; all other partials continue to use it (partial methods share the same type scope).

---

## Coordinator / Engine responsibility map

| Concern | Owner | Key files |
|---------|-------|-----------|
| Message publish pipeline | **Coordinator** | `Producer.cs`, `StreamBrokerAdminOperations` |
| Message consume pipeline | **Coordinator** | `Consumer.cs`, `StreamConsumerRuntime` |
| Interceptor pipeline (build + execute) | **Coordinator** | `Lifecycle.cs` (`BuildPipeline`), `Pipeline/` |
| Leader election (per-coordinator) | **Coordinator** | `Leadership.cs`, `CoordinatorLeaderResource` const |
| Health / SLO evaluation | **Coordinator** | `Health.cs`, `StreamHealthEvaluator` |
| Observability counters | **Coordinator** | `Observability.cs`, `StreamObservabilityTracker` |
| Rollout governance | **Coordinator** | `Rollout.cs` |
| EOS transactions | **Coordinator** | `Transaction.cs`, `InProcessStreamTransaction` |
| Admin pass-through | **Coordinator** | `Admin.cs` → `StreamBrokerAdminOperations` |
| Lifecycle guard (`ThrowIfNotRunning`) | **Coordinator** | `Lifecycle.cs` |
| Cluster metadata store | **Engine** | `ClusterMetadataStore` |
| Group membership / rebalance | **Engine** | `ConsumerGroupCoordinator`, `GroupRebalanceProtocol` |
| Cluster-wide controller / leader | **Engine** | `ClusterController`, `ControllerResourceName` const |
| Node identity / lifecycle | **Engine** | `BeepStreamingNode`, `BeepStreamingCluster` |
| Replication | **Engine** | `ReplicationManager`, `ReplicaFetcher` |
| Routing (cluster-aware) | **Engine** | `ClusterRouter`, `KeySharedRouter` |
| Node registry / persistence | **Engine** | `JsonFileNodeRepository`, `FileBackedNodeRegistry` |

**Boundary rule:** The Coordinator layer talks to the Engine layer only via:
1. `IBrokerAdapter` (injected)
2. `IBrokerAdminClient` (injected or via `Admin.cs` pass-through)
3. `ILeaderElection` for its own leadership (not cluster controller leadership)

The Coordinator layer must **not** hold a reference to `ClusterController`, `ConsumerGroupCoordinator`, or `BeepStreamingCluster`.

---

## Implementation checklist

- [ ] Read `EventStreamingCoordinator.Transaction.cs` lines 169–198 to confirm exact nested class body
- [ ] Create `Beep.StreamingEvents/Coordinator/InProcessStreamTransaction.cs` with extracted class
- [ ] Remove the nested `private sealed class InProcessStreamTransaction` from `Transaction.cs`
- [ ] Verify `Transaction.cs` still compiles (it accesses `InProcessStreamTransaction` as a sibling internal type — same namespace, same assembly)
- [ ] Run `grep -rn "ThrowIfNotRunning"` — confirm declaration location; move to `Lifecycle.cs` if needed
- [ ] Add XML doc to `CoordinatorLeaderResource` const in `Leadership.cs`
- [ ] Add XML doc to `ControllerResourceName` const in `ClusterController.cs`
- [ ] `dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj` — zero errors
- [ ] `dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj` — all green

---

## Intentional behavior changes

None. The `InProcessStreamTransaction` class is moved, not modified. Its behavior is identical.

---

## Verification

```bash
dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj
```

---

## Rollback

Delete `Coordinator/InProcessStreamTransaction.cs`; restore nested class in `Transaction.cs`; revert any `ThrowIfNotRunning` move.

---

## Follow-ups

- If future phases add more pure helper classes with zero coordinator field references, apply the same extraction pattern.
- The "Coordinator must not reference ClusterController" boundary rule could be enforced with an architecture unit test (e.g. using `ArchUnitNET` or `NetArchTest`) — tracked as a future improvement.
