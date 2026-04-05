# Phase 05 — Topic Management

> **Goal**: Full topic CRUD UI — list with search/filter/pagination, topic detail with partition viewer and config editor, create topic dialog, delete with confirmation.  
> **Reference**: Kafka UI "Topics" section.  
> **Depends on**: Phase 03 (Topics Fluxor store), Phase 04 (shared components).

---

## R3 Alignment Notes

- **DTOs from core**: `TopicSummaryDto`, `TopicDetailDto`, `PartitionInfoDto`, `CreateTopicDto`, `TopicConfigDto` — from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`
- **Form models**: `TopicCreateFormModel` in `Web.Web/Models/ViewModels/` maps to core `CreateTopicDto` on submit
- **New admin methods**: `PurgeTopicAsync` (purge all messages from topic), `GetTopicPartitionsAsync`
- **Enhanced detail view**: Topic encryption config link (Phase 23), retention policy view
## UI Wireframe

```
Topics                                    [+ Create Topic]
────────────────────────────────────────────────────────
🔍 Search topics...          Filter: [All ▼] [Internal ☐]
────────────────────────────────────────────────────────
Name              Partitions  Replication  Messages   Size
orders            8           3            1.2M       45 MB  [→]
payments          4           3            450k       12 MB  [→]
__consumer_offsets 50         3            —          internal  [→]
────────────────────────────────────────────────────────
Showing 1–25 of 42          [< Prev]  [1]  [2]  [Next >]

─── Topic Detail: orders ─────────────────────────────────
[Partitions] [Configuration] [Messages ›]

Partition  Leader   Replicas   ISR    Start   End     Lag
0          node-a   a,b,c      a,b,c  100     148k    0
1          node-b   b,c,a      b,c,a  0       200k    0
```

---

## TODO Checklist

### 05-A — Topic List Page

**Folder**: `Components/Pages/Topics/`

#### `TopicList.razor`
- [ ] `@page "/topics"`
- [ ] `MudTable` with server-side pagination
- [ ] Search text field → debounced dispatch `LoadTopicsAction(search: value)`
- [ ] Columns: Name (link to detail), Partitions, Replication Factor, Message Count, Size, Internal badge
- [ ] Row click → navigate to `/topics/{name}`
- [ ] Header action: `[+ Create Topic]` button → open `CreateTopicDialog`

#### `TopicList.razor.cs`
- [ ] `IState<TopicsState>`, `IDispatcher`
- [ ] `OnInitialized` → `LoadTopicsAction`
- [ ] `TableServerReload` method: dispatches `LoadTopicsAction(page, pageSize, search)`
- [ ] `string FormatSize(long bytes)` helper

### 05-B — Topic Detail Page

**Folder**: `Components/Pages/Topics/`

#### `TopicDetail.razor`
- [ ] `@page "/topics/{TopicName}"`
- [ ] Three-tab `MudTabs`: **Partitions**, **Configuration**, **Messages** (links to Messages phase)
- [ ] Partitions tab: `MudTable` with partition info — PartitionId, Leader, Replicas, ISR, StartOffset, EndOffset
- [ ] Config tab: key-value grid with inline edit (dispatches `UpdateTopicConfigCommand`)
- [ ] Breadcrumb: Home › Topics › {name}
- [ ] Header: topic name + badge (internal/custom) + Delete button

#### `TopicDetail.razor.cs`
- [ ] `[Parameter] public string TopicName { get; set; } = ""`
- [ ] `OnParametersSet` → dispatch `SelectTopicAction(TopicName)`
- [ ] Delete handler → shows `ConfirmDialog` → dispatches `DeleteTopicAction`

### 05-C — Create Topic Dialog

**Folder**: `Components/Pages/Topics/`

#### `CreateTopicDialog.razor`
- [ ] `MudDialog` wrapper
- [ ] Form fields: Topic Name (required, no spaces), Partition Count (1–100), Replication Factor (1–N), Cleanup Policy (delete/compact)
- [ ] Additional config as key-value pairs (add/remove rows)
- [ ] Validation: `DataAnnotationsValidator` + `MudForm`
- [ ] Submit → dispatches `CreateTopicAction(viewModel)` → close on success

#### `CreateTopicDialog.razor.cs`
- [ ] `[CascadingParameter] MudDialogInstance MudDialog { get; set; }`
- [ ] `TopicCreateViewModel Model { get; set; } = new()`
- [ ] `MudForm _form` ref for validation
- [ ] `IsSubmitting` property for loading button state

### 05-D — Shared PartitionBar Component

**Folder**: `Components/Shared/`

#### `PartitionBar.razor`
- [ ] Input: `int PartitionId`, `long StartOffset`, `long EndOffset`, `bool IsLeader`
- [ ] Visual segment bar showing partition fill level
- [ ] Tooltip with offset details

### 05-E — Fluxor Actions (additions to Phase 03)

- [ ] `LoadTopicsAction(int Page, int PageSize, string? Search)`
- [ ] `LoadTopicDetailAction(string TopicName)`  
- [ ] `CreateTopicAction(TopicCreateViewModel Model)`
- [ ] `CreateTopicSuccessAction(TopicSummaryDto Topic)`
- [ ] `CreateTopicFailedAction(string Error)`
- [ ] `DeleteTopicAction(string TopicName)`
- [ ] `DeleteTopicSuccessAction(string TopicName)`
- [ ] `UpdateTopicConfigAction(string TopicName, Dictionary<string, string> Config)`

---

## Target File List

| File | Action |
|------|--------|
| `Pages/Topics/TopicList.razor` | Create |
| `Pages/Topics/TopicList.razor.cs` | Create |
| `Pages/Topics/TopicDetail.razor` | Create |
| `Pages/Topics/TopicDetail.razor.cs` | Create |
| `Pages/Topics/CreateTopicDialog.razor` | Create |
| `Pages/Topics/CreateTopicDialog.razor.cs` | Create |
| `Components/Shared/PartitionBar.razor` | Create |
| `Store/Topics/TopicsState.cs` | Create (or update) |
| `Store/Topics/TopicsActions.cs` | Create (or update) |
| `Store/Topics/TopicsReducers.cs` | Create (or update) |
| `Store/Topics/TopicsEffects.cs` | Create (or update) |

---

## Verification Criteria

1. `/topics` renders a `MudTable` — no crash when topics list is empty
2. Search dispatches `LoadTopicsAction` — visible in Redux DevTools
3. Clicking a topic row navigates to `/topics/{name}`
4. `/topics/{name}` shows Partitions tab with `PartitionInfoDto` rows
5. Opening Create Topic dialog → filling form → submitting dispatches `CreateTopicAction`
6. Delete confirmation dialog appears before dispatch
7. Internal topics show an "Internal" badge
8. Pagination works (page 2 dispatches with correct page number)
