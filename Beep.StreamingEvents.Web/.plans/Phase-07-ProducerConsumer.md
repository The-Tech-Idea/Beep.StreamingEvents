# Phase 07 — Message Browser & Producer

> **Goal**: Message browsing with filter/search/pagination, live-tail mode, and an inline message producer panel — similar to Kafka UI "Messages" view.  
> **Depends on**: Phase 05 (Topics), Phase 03 (Messages store).

---

## R3 Alignment Notes

- **DTOs from core**: `MessageDto`, `MessageFilterDto`, `ProduceMessageDto`, `MessageBatchDto`
- **Form models**: `MessageFilterFormModel`, `ProduceMessageFormModel` in `Web.Web/Models/ViewModels/`
- **New admin methods**: `ProduceBatchAsync` (batch produce multiple messages), `TailMessagesAsync` (SSE stream)
- **SignalR push**: `EventTailEntryViewModel` from Web.Contracts for live message tail (Phase 15)

## UI Wireframe

```
Messages — Topic: orders
─────────────────────────────────────────────────────────
Partition: [All ▼]   From: [Earliest ▼]   Max: [100 ▼]
Key contains: [___________]   [🔍 Search]   [▶ Live Tail]
─────────────────────────────────────────────────────────
Offset   Partition  Timestamp            Key         Size
148,432  0          2026-03-27 10:14:22  order-991   256 B  [▶]
148,431  0          2026-03-27 10:14:21  order-990   241 B  [▶]

─── Expanded Message ──────────────────────────────────
Key:     order-991
Headers: correlation-id: abc123
Value:   { "orderId": "991", "amount": 49.99, ... }
                                    [Copy] [Re-produce]
─────────────────────────────────────────────────────────
[Produce Message]
Topic: orders  Key: [___]  Value: [___________]  [Send]
```

---

## TODO Checklist

### 07-A — Message Browser Page

**Folder**: `Components/Pages/Messages/`

#### `MessageBrowser.razor`
- [ ] `@page "/messages/{TopicName}"`
- [ ] Filter bar: Partition selector, From (Earliest/Latest/Offset), Max Messages, Key Contains
- [ ] `MudTable` with rows: Offset, Partition, Timestamp, Key (truncated), Size
- [ ] Expandable row → shows full key, headers KV table, value (syntax highlighted)
- [ ] `[▶ Live Tail]` toggle button — when active, uses SignalR tail feed (Phase 15)
- [ ] `[Produce Message]` collapse panel at bottom
- [ ] Breadcrumb: Home › Topics › {TopicName} › Messages

#### `MessageBrowser.razor.cs`
- [ ] `[Parameter] public string TopicName { get; set; } = ""`
- [ ] `IState<MessagesState>`, `IDispatcher`
- [ ] `MessageFilterViewModel Filter { get; set; } = new()`
- [ ] `SearchMessages()` → dispatches `LoadMessagesAction(TopicName, Filter)`
- [ ] `HashSet<long> _expandedOffsets` — tracks which rows are expanded
- [ ] `ToggleRow(long offset)` — add/remove from set
- [ ] `bool IsTailing` → bound to toggle button
- [ ] `StartTail` / `StopTail` stubs (wired in Phase 15)

### 07-B — Message Value Viewer Component

**Folder**: `Components/Shared/`

#### `MessageValueViewer.razor`
- [ ] Input: `string? Value`, `string Encoding`
- [ ] If JSON: pretty-print with syntax highlighting (pre + CSS class `language-json` for Prism.js via JS interop, or use `MudBlazor` code block)
- [ ] Copy to clipboard button
- [ ] Toggle JSON ↔ Raw view

### 07-C — Message Producer Panel

**Folder**: `Components/Pages/Messages/`

#### `MessageProducerPanel.razor`
- [ ] Inline collapsible panel (not a dialog — stays in context)
- [ ] Fields: Key (optional), Value (textarea, resizable), Partition (optional), Headers (add/remove rows)
- [ ] `[Send]` → dispatches `ProduceMessageAction(TopicName, viewModel)`
- [ ] Success: green snackbar + clear form
- [ ] `IsSending` property for loading state

#### `MessageProducerPanel.razor.cs`
- [ ] `[Parameter] public string TopicName { get; set; } = ""`
- [ ] `ProduceMessageViewModel Model { get; set; } = new()`
- [ ] Inject `IDispatcher`, `INotificationService`

### 07-D — Fluxor Actions

- [ ] `LoadMessagesAction(string TopicName, MessageFilterViewModel Filter)`
- [ ] `LoadMessagesSuccessAction(IReadOnlyList<MessageDto> Messages)`
- [ ] `LoadMessagesFailedAction(string Error)`
- [ ] `ProduceMessageAction(string TopicName, ProduceMessageViewModel Model)`
- [ ] `ProduceMessageSuccessAction`
- [ ] `ProduceMessageFailedAction(string Error)`
- [ ] `StartMessageTailAction(string TopicName, int? Partition)`
- [ ] `StopMessageTailAction`
- [ ] `MessageTailReceivedAction(MessageDto Message)` (dispatched from SignalR in Phase 15)

### 07-E — JS Interop for Copy

**File**: `Web.Web/wwwroot/js/clipboard.js`
- [ ] `window.copyToClipboard = async (text) => await navigator.clipboard.writeText(text)`
- [ ] Called from `MessageValueViewer` via `IJSRuntime`

---

## Target File List

| File | Action |
|------|--------|
| `Pages/Messages/MessageBrowser.razor` | Create |
| `Pages/Messages/MessageBrowser.razor.cs` | Create |
| `Pages/Messages/MessageProducerPanel.razor` | Create |
| `Pages/Messages/MessageProducerPanel.razor.cs` | Create |
| `Components/Shared/MessageValueViewer.razor` | Create |
| `wwwroot/js/clipboard.js` | Create |
| `Store/Messages/*` (4 files) | Create |

---

## Verification Criteria

1. `/messages/{topic}` opens and dispatches `LoadMessagesAction`
2. Filter change + search button loads new messages
3. Row expand shows full value in `MessageValueViewer`
4. Copy button calls JS interop without error
5. Producer panel shows/hides on toggle
6. Producing a message dispatches action and shows toast
7. `IsTailing` state toggle doesn't crash (SignalR wired in Phase 15)
