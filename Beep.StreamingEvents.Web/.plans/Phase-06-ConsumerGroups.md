# Phase 06 — Consumer Groups

> **Goal**: Consumer group list with lag dashboard, group detail with per-partition offset viewer, and offset reset dialog.  
> **Reference**: Kafka UI "Consumer Groups" + Lag Explorer.  
> **Depends on**: Phase 03 (Consumers store), Phase 05 (Topics exist for context).

---

## R3 Alignment Notes

- **DTOs from core**: `ConsumerGroupSummaryDto`, `ConsumerGroupDetailDto`, `ConsumerMemberDto`, `PartitionLagDto`, `ResetOffsetDto`
- **Form models**: `ResetOffsetFormModel` in `Web.Web/Models/ViewModels/` maps to core `ResetOffsetDto`
- **New admin method**: `GetConsumerLagAsync(groupId)` — dedicated lag endpoint
- **SignalR push**: `ConsumerLagUpdateViewModel` from Web.Contracts for real-time lag updates (Phase 15)
## UI Wireframe

```
Consumer Groups
─────────────────────────────────────────────────────
🔍 Search groups...              State: [All ▼]
─────────────────────────────────────────────────────
Group ID          State      Members  Total Lag  Topics
order-processor   Stable     3        0          orders, dlq-orders    [→]
payment-checker   Rebalancing 2       1,240      payments              [→]
analytics-sink    Stable     1        45,000     orders, events        [→]
─────────────────────────────────────────────────────

─── Group Detail: order-processor ────────────────────
State: Stable  Members: 3  Total Lag: 0

Members:
member-1  consumer-app-1  host-192.168.1.10  [orders:0,1,2]
member-2  consumer-app-1  host-192.168.1.11  [orders:3,4,5]

Partition Offsets:
Topic    Partition  Current  End     Lag    [Reset Offset]
orders   0          148,432  148,432  0
orders   1          200,001  200,001  0
```

---

## TODO Checklist

### 06-A — Consumer Group List Page

**Folder**: `Components/Pages/Consumers/`

#### `ConsumerGroupList.razor`
- [ ] `@page "/consumers"`
- [ ] `MudTable` server-side
- [ ] Columns: Group ID (link), State (badge), Member Count, Total Lag (with colour: 0=green, low=amber, high=red), Assigned Topics chips
- [ ] Filter: search + state dropdown (All / Stable / Rebalancing / Dead / Empty)
- [ ] Row click → navigate `/consumers/{groupId}`

#### `ConsumerGroupList.razor.cs`
- [ ] `IState<ConsumersState>`, `IDispatcher`
- [ ] `OnInitialized` → `LoadConsumerGroupsAction`
- [ ] State filter handled client-side from store (no extra API call)
- [ ] `string StateFilterSelection { get; set; } = "All"` — filters `Groups.Items`

### 06-B — Consumer Group Detail Page

**Folder**: `Components/Pages/Consumers/`

#### `ConsumerGroupDetail.razor`
- [ ] `@page "/consumers/{GroupId}"`
- [ ] Two-tab `MudTabs`: **Members**, **Partition Offsets**
- [ ] Members tab: table of `ConsumerMemberDto` — MemberId, ClientId, Host, Assigned Topics
- [ ] Partitions tab: table grouped by topic — Topic, Partition, CurrentOffset, EndOffset, Lag, LagBar visual
- [ ] Breadcrumb: Home › Consumer Groups › {groupId}
- [ ] Header action: `[Reset Offsets]` button → open `ResetOffsetDialog`
- [ ] Lag summary: total lag count + warning if > 10,000

#### `ConsumerGroupDetail.razor.cs`
- [ ] `[Parameter] public string GroupId { get; set; } = ""`
- [ ] `OnParametersSet` → `LoadConsumerGroupDetailAction(GroupId)`
- [ ] Computed: `IEnumerable<PartitionLagDto> HighLagPartitions` → lag > 1000

### 06-C — Lag Visualization Component

**Folder**: `Components/Shared/`

#### `LagBar.razor`
- [ ] Input: `long Lag`, `long MaxLag = 10000`
- [ ] Renders a `MudProgressLinear` with colour based on severity
- [ ] Colour thresholds: 0 = green, ≤1000 = amber, >1000 = red

#### `LagSummaryChart.razor` + `.razor.cs`
- [ ] Input: `IReadOnlyList<PartitionLagDto> Lags`
- [x] Renders bar chart (MudBlazor MudChart) showing lag per partition
- [ ] Groups by topic if multiple topics present

### 06-D — Reset Offset Dialog

**Folder**: `Components/Pages/Consumers/`

#### `ResetOffsetDialog.razor`
- [ ] `MudDialog`
- [ ] Fields: Topic selector (from group's topics), Reset Mode radio (Earliest / Latest / To Specific Offset), Offset input (shown when mode = specific)
- [ ] Warning callout: "This will reset offsets for all partitions of the selected topic."
- [ ] Submit → dispatches `ResetConsumerOffsetAction(groupId, viewModel)`

#### `ResetOffsetDialog.razor.cs`
- [ ] `[CascadingParameter] MudDialogInstance MudDialog { get; set; }`
- [ ] `[Parameter] public string GroupId { get; set; } = ""`
- [ ] `[Parameter] public IReadOnlyList<string> Topics { get; set; } = Array.Empty<string>()`
- [ ] `ResetOffsetViewModel Model { get; set; } = new()`

### 06-E — Fluxor Actions

- [ ] `LoadConsumerGroupsAction(int Page, int PageSize, string? Search, string? StateFilter)`
- [ ] `LoadConsumerGroupsSuccessAction(PagedResult<ConsumerGroupSummaryDto> Groups)`
- [ ] `LoadConsumerGroupDetailAction(string GroupId)`
- [ ] `LoadConsumerGroupDetailSuccessAction(ConsumerGroupDetailDto Detail)`
- [ ] `ResetConsumerOffsetAction(string GroupId, ResetOffsetViewModel Model)`
- [ ] `ResetConsumerOffsetSuccessAction(string GroupId)`
- [ ] `ResetConsumerOffsetFailedAction(string GroupId, string Error)`

---

## Target File List

| File | Action |
|------|--------|
| `Pages/Consumers/ConsumerGroupList.razor` | Create |
| `Pages/Consumers/ConsumerGroupList.razor.cs` | Create |
| `Pages/Consumers/ConsumerGroupDetail.razor` | Create |
| `Pages/Consumers/ConsumerGroupDetail.razor.cs` | Create |
| `Pages/Consumers/ResetOffsetDialog.razor` | Create |
| `Pages/Consumers/ResetOffsetDialog.razor.cs` | Create |
| `Components/Shared/LagBar.razor` | Create |
| `Components/Shared/LagSummaryChart.razor` | Create |
| `Components/Shared/LagSummaryChart.razor.cs` | Create |
| `Store/Consumers/*` (4 files) | Create |

---

## Verification Criteria

1. `/consumers` renders table — no crash when list is empty
2. Lag column shows coloured values: green 0, amber 500, red 50000
3. Navigating to `/consumers/{groupId}` loads detail
4. Members tab shows member list
5. Partitions tab shows per-partition lag with `LagBar`
6. Reset Offset dialog opens, validates, dispatches correct action
7. `LagSummaryChart` renders with mock data from state
