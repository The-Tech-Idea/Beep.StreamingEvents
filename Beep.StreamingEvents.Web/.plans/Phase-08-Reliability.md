# Phase 08 — Reliability (DLQ, Sagas, Outbox)

> **Goal**: Dead Letter Queue browser with single-message replay, Saga instance tracker with step timeline, and Outbox monitor.  
> **Reference**: Kafka dead letter topic browser + saga orchestration dashboards.  
> **Depends on**: Phase 03 (Reliability store), Phase 04 (shared components).

---

## R3 Alignment Notes

- **DTOs from core**: `DlqEntryDto`, `DlqReplayDto`, `DlqPurgeDto`, `SagaInstanceDto`, `SagaStepDto`, `OutboxEntryDto`
- **R3 Sprint 02 enhancements**: `SagaStepDto` now includes `CompensationStatus` property (Pending/InProgress/Completed/Failed)
- **New admin methods**: `GetDlqStatsAsync` (aggregated DLQ statistics), `GetSagaTimeoutsAsync` (timeout monitoring)
- **Enhanced saga timeline**: Show compensation status per step using the new `CompensationStatus` field
- **SignalR push**: `DlqAlertViewModel` from Web.Contracts for real-time DLQ alerts (Phase 15)
## UI Wireframe

```
Dead Letter Queue
─────────────────────────────────────────────────────
🔍 Filter by topic / error type...    [Purge All] ⚠
─────────────────────────────────────────────────────
Original Topic  Error Type      Retries  Age      [Actions]
orders          DeserializeEx   3        2h ago   [Replay] [View]
payments        TimeoutEx       1        5m ago   [Replay] [View]
─────────────────────────────────────────────────────

─── DLQ Entry Detail ─────────────────────────────────
Original: orders  Partition: 0  Offset: 148,400
Error: Newtonsoft.Json.JsonReaderException — unexpected token
Payload: { "orderId": null, ... }
[Replay to Original Topic]  [Replay to Custom Topic]

─── Sagas ────────────────────────────────────────────
Saga ID   Type            Step            Status    Age
saga-001  OrderSaga       Step3:Ship      Running   2h
saga-002  PaymentSaga     Step2:Charge    Failed    5m  [Compensate]
```

---

## TODO Checklist

### 08-A — DLQ Browser Page

**Folder**: `Components/Pages/Reliability/`

#### `DlqBrowser.razor`
- [ ] `@page "/dlq"`
- [ ] `MudTable` with filter: search (topic / error), date range picker
- [ ] Columns: Original Topic, Error Type (truncated), Retry Count, Enqueued At (relative: "2h ago"), Actions
- [ ] `[Replay]` button per row → opens `ReplayDlqDialog`
- [ ] `[View]` button per row → expands row with full payload
- [ ] `[Purge All]` button with orange danger confirmation
- [ ] Empty state: "No dead letter entries. 🎉"

#### `DlqBrowser.razor.cs`
- [ ] `IState<ReliabilityState>`, `IDispatcher`
- [ ] `OnInitialized` → `LoadDlqEntriesAction`
- [ ] `string SearchTerm { get; set; }`
- [ ] Computed `IEnumerable<DlqEntryDto> FilteredEntries` — client-side filter on loaded data
- [ ] `OpenReplayDialog(DlqEntryDto entry)` → opens `ReplayDlqDialog`
- [ ] `ConfirmPurge()` → shows `MudMessageBox` → dispatches `PurgeDlqAction`

### 08-B — DLQ Entry Detail Viewer

**Folder**: `Components/Pages/Reliability/`

#### `DlqEntryDetail.razor`
- [ ] Input: `DlqEntryDto? Entry`
- [ ] Shows: original topic/partition/offset, error message, full stack trace (collapsed by default), payload via `MessageValueViewer`
- [ ] Timeline: Enqueued → Attempt 1 → Attempt 2 → Attempt 3

### 08-C — Replay DLQ Dialog

**Folder**: `Components/Pages/Reliability/`

#### `ReplayDlqDialog.razor`
- [ ] `MudDialog`
- [ ] Default target topic = original topic
- [ ] Option: override target topic (text field)
- [ ] Submit → dispatches `ReplayDlqEntryAction(entryId, targetTopic?)`

#### `ReplayDlqDialog.razor.cs`
- [ ] `[Parameter] public DlqEntryDto Entry { get; set; } = default!`
- [ ] `bool UseCustomTopic { get; set; }`
- [ ] `string TargetTopic { get; set; }` bound to input

### 08-D — Saga Tracker Page

**Folder**: `Components/Pages/Reliability/`

#### `SagaTracker.razor`
- [ ] `@page "/sagas"`
- [ ] `MudTable` with columns: Saga ID, Type, Current Step, Status (badge), Started At, Duration
- [ ] Row expandable → shows `SagaStepTimeline`
- [ ] Filter by status: Running / Failed / Completed / Compensating
- [ ] `[Compensate]` button for Failed sagas → `ConfirmDialog` → `CompensateSagaAction`

#### `SagaTracker.razor.cs`
- [ ] `IState<ReliabilityState>`, `IDispatcher`
- [ ] `string StatusFilter { get; set; } = "All"`
- [ ] Computed `FilteredSagas`

### 08-E — Saga Step Timeline Component

**Folder**: `Components/Shared/`

#### `SagaStepTimeline.razor`
- [ ] Input: `IReadOnlyList<SagaStepDto> Steps`
- [ ] Renders `MudTimeline` (MudBlazor) with step name, status, and timestamp
- [ ] Step colours: Completed→green, Running→blue, Failed→red, Pending→grey

### 08-F — Outbox Monitor Page

**Folder**: `Components/Pages/Reliability/`

#### `OutboxMonitor.razor`
- [ ] `@page "/outbox"`
- [ ] `MudTable`: EntryId, Topic, ScheduledAt, Dispatched (bool), DispatchedAt
- [ ] Filter: pending only checkbox
- [ ] Refresh button

#### `OutboxMonitor.razor.cs`
- [ ] Minimal — loads `OutboxEntriesAction` on init, refreshes on button click

### 08-G — Fluxor Actions

- [ ] `LoadDlqEntriesAction`
- [ ] `LoadDlqEntriesSuccessAction(IReadOnlyList<DlqEntryDto> Entries)`
- [ ] `ReplayDlqEntryAction(string EntryId, string? TargetTopic)`
- [ ] `ReplayDlqEntrySuccessAction(string EntryId)`
- [ ] `PurgeDlqAction`
- [ ] `LoadSagaInstancesAction`
- [ ] `LoadSagaInstancesSuccessAction(IReadOnlyList<SagaInstanceDto> Instances)`
- [ ] `CompensateSagaAction(string SagaId)`
- [ ] `CompensateSagaSuccessAction(string SagaId)`
- [ ] `LoadOutboxEntriesAction`
- [ ] `LoadOutboxEntriesSuccessAction(IReadOnlyList<OutboxEntryDto> Entries)`

---

## Target File List

| File | Action |
|------|--------|
| `Pages/Reliability/DlqBrowser.razor` | Create |
| `Pages/Reliability/DlqBrowser.razor.cs` | Create |
| `Pages/Reliability/DlqEntryDetail.razor` | Create |
| `Pages/Reliability/ReplayDlqDialog.razor` | Create |
| `Pages/Reliability/ReplayDlqDialog.razor.cs` | Create |
| `Pages/Reliability/SagaTracker.razor` | Create |
| `Pages/Reliability/SagaTracker.razor.cs` | Create |
| `Pages/Reliability/OutboxMonitor.razor` | Create |
| `Pages/Reliability/OutboxMonitor.razor.cs` | Create |
| `Components/Shared/SagaStepTimeline.razor` | Create |
| `Store/Reliability/*` (4 files) | Create |

---

## Verification Criteria

1. `/dlq` renders table — empty state shown when no entries
2. Expanding a row shows `DlqEntryDetail` with payload
3. Replay dialog opens, validates topic, dispatches action
4. Purge shows confirmation before dispatching
5. `/sagas` renders saga list — Failed sagas show `[Compensate]` button
6. Expanding a saga row shows `SagaStepTimeline` with correct colours
7. `/outbox` renders + pending filter works
8. All actions tracked in Redux DevTools
