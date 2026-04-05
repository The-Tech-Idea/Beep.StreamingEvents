# Phase 6 — Dead Letter Queue (DLQ)

**Goal**: Inspect, replay, watch, and purge dead-lettered messages.

**Estimated effort**: 3 days  
**Prerequisite**: Phase 2 (topics), Phase 3 (produce/consume). A `dead.letters` topic exists
or is auto-created; `IDeadLetterWriter` and `IDlqReprocessor` are available from the engine.

---

## Command Tree

```
beep-stream dlq list    [<topic>]                     All DLQ topics (or filtered by source topic)
beep-stream dlq inspect <dlq-topic>                   Browse entries (paginated, filterable)
beep-stream dlq replay  <dlq-topic>  [options]         Re-produce messages to source topic
beep-stream dlq purge   <dlq-topic>  [--confirm]       Delete all messages from DLQ topic
beep-stream dlq watch   [<dlq-topic>]                  Live tail new DLQ arrivals
beep-stream dlq stats   <dlq-topic>                    Aggregate counts + error reason breakdown
```

---

## Command Details

### `dlq list [<topic>]`

Shows all topics whose name ends with `.dlq` (by convention) or that are registered in the
DLQ metadata store.

```
Dead Letter Topics
┌────────────────────────────────┬──────────┬──────────────────────────┐
│ DLQ Topic                      │ Messages │ Last Arrival             │
├────────────────────────────────┼──────────┼──────────────────────────┤
│ orders.created.dlq             │    42    │ 2026-03-24 13:41:00 UTC  │
│ payments.processed.dlq         │     0 ✓  │ —                        │
│ notifications.sent.dlq         │     7    │ 2026-03-24 13:38:00 UTC  │
└────────────────────────────────┴──────────┴──────────────────────────┘
```

### `dlq inspect <dlq-topic>`

Paginated browse through dead-lettered items. Default: 20 entries per page.

```
DLQ: orders.created.dlq  (42 messages)  Page 1/3

┌────┬──────────────┬─────────────────────┬──────────────────────────────────────────┬──────────────────────────┐
│ #  │ Offset       │ Arrived             │ Error Reason                             │ Payload Preview          │
├────┼──────────────┼─────────────────────┼──────────────────────────────────────────┼──────────────────────────┤
│  1 │ 10483        │ 2026-03-24 13:00:00 │ DeserializationFailure: missing field    │ {"orderId":"abc",…       │
│  2 │ 10490        │ 2026-03-24 13:05:00 │ ProcessingFailed: payment gateway 503   │ {"orderId":"xyz",…       │
│ ...│ ...          │ ...                 │ ...                                      │ ...                      │
└────┴──────────────┴─────────────────────┴──────────────────────────────────────────┴──────────────────────────┘
[n] Next page   [p] Prev page   [v <#>] View full message   [r <#>] Replay one   [q] Quit
```

Interactive keys work in both REPL mode and interactive terminal sessions.  
With `--no-interactive`, renders the first page and exits.

Flag: `--filter "reason=DeserializationFailure"` restricts to matching reason codes.

### `dlq replay <dlq-topic>`

```
Options:
  --target       <topic>   Override destination topic (default: source topic from metadata)
  --filter       "reason=X"  Replay only entries matching filter
  --max          <n>       Replay at most N entries
  --rate         <msgs/s>  Rate-limit replay (default: unlimited)
  --dry-run               Show what would be replayed without actually producing
  --mark-replayed         Mark entries as replayed in DLQ metadata (prevents double-replay)
  --remove                Remove replayed entries from DLQ after successful produce
```

Output:
```
Replaying orders.created.dlq → orders.created  (42 entries)
  ████████████████████████ 42/42  12 msg/s  00:00:03

✓ 42 messages replayed successfully.
  Warnings: 0
  Failures: 0
```

### `dlq purge <dlq-topic>`

Requires `--confirm` (or interactive prompt).  
Calls `IDlqReprocessor.PurgeAsync` (or deletes from storage directly).

### `dlq watch [<dlq-topic>]`

Tails new arrivals using a polling or change-notification mechanism.  
Renders as a live scrolling table (similar to `consume --format table`).  
Highlights ERROR in red if `reason` contains `Failed`.

```
Watching DLQ arrivals  [orders.created.dlq]   Ctrl-C to stop

→ offset 10499  2026-03-24 13:42:35  ProcessingFailed: timeout  {"orderId":"mnp"…
→ offset 10500  2026-03-24 13:42:36  DeserializationFailure     {"orderId":null…
```

### `dlq stats <dlq-topic>`

```
DLQ Statistics: orders.created.dlq

Total messages : 42
Oldest entry   : 2026-03-23 08:12:00 UTC
Newest entry   : 2026-03-24 13:41:00 UTC

Error Reason Breakdown
┌────────────────────────────────────────┬───────┬───────────┐
│ Reason                                 │ Count │ %         │
├────────────────────────────────────────┼───────┼───────────┤
│ ProcessingFailed: payment gateway 503  │  27   │  64.3%    │
│ DeserializationFailure                 │  12   │  28.6%    │
│ ValidationError: missing required field│   3   │   7.1%    │
└────────────────────────────────────────┴───────┴───────────┘
```

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Commands/Dlq/DlqListCommand.cs` | Enumerate DLQ topics |
| `Commands/Dlq/DlqInspectCommand.cs` | Paginated browse with interactive keys |
| `Commands/Dlq/DlqReplayCommand.cs` | Rate-limited re-produce with progress |
| `Commands/Dlq/DlqPurgeCommand.cs` | Confirm + delete all |
| `Commands/Dlq/DlqWatchCommand.cs` | Live tail new arrivals |
| `Commands/Dlq/DlqStatsCommand.cs` | Aggregate + reason breakdown |
| `Services/DlqWatchService.cs` | Poll loop for new DLQ arrivals |
| `Rendering/DlqInspectRenderer.cs` | Pagination table + interactive key handler |
| `Rendering/DlqReplayProgressRenderer.cs` | Spectre Live progress panel |
| `Rendering/DlqStatsRenderer.cs` | Reason breakdown table |

---

## `Services/DlqWatchService.cs`

```csharp
public sealed class DlqWatchService
{
    private readonly IStorageProvider _storage;
    private readonly TimeSpan _pollInterval = TimeSpan.FromSeconds(1);

    public async Task WatchAsync(
        string dlqTopic,
        Func<ConsumeResult, Task> onArrival,
        CancellationToken ct)
    {
        long lastOffset = await _storage.GetHighWaterMarkAsync(dlqTopic, 0, ct);

        using var timer = new PeriodicTimer(_pollInterval);
        while (await timer.WaitForNextTickAsync(ct))
        {
            var hwm = await _storage.GetHighWaterMarkAsync(dlqTopic, 0, ct);
            if (hwm > lastOffset)
            {
                var messages = await _storage.ConsumeRangeAsync(dlqTopic, 0, lastOffset, hwm, ct);
                foreach (var msg in messages)
                    await onArrival(msg);
                lastOffset = hwm;
            }
        }
    }
}
```

---

## Deliverables Checklist

- [ ] `Commands/Dlq/DlqListCommand.cs`
- [ ] `Commands/Dlq/DlqInspectCommand.cs` — pagination + interactive keys
- [ ] `Commands/Dlq/DlqReplayCommand.cs` — filter, rate, dry-run, remove flags
- [ ] `Commands/Dlq/DlqPurgeCommand.cs`
- [ ] `Commands/Dlq/DlqWatchCommand.cs`
- [ ] `Commands/Dlq/DlqStatsCommand.cs`
- [ ] `Services/DlqWatchService.cs`
- [ ] `Rendering/DlqInspectRenderer.cs` — paginated table
- [ ] `Rendering/DlqReplayProgressRenderer.cs`
- [ ] `Rendering/DlqStatsRenderer.cs`
- [ ] All 6 commands registered under `dlq` branch

---

## Acceptance Criteria

1. `beep-stream dlq list` shows all `.dlq` topics with count and last-arrival.
2. `beep-stream dlq inspect orders.created.dlq` renders first page of 20 entries.
3. `beep-stream dlq replay orders.created.dlq --dry-run` shows count without producing.
4. `beep-stream dlq replay orders.created.dlq --max 10 --remove` replays 10, removes them.
5. `beep-stream dlq stats orders.created.dlq` prints the reason breakdown table.
6. `beep-stream dlq watch orders.created.dlq` prints new arrivals as they appear; Ctrl-C exits cleanly.
7. `beep-stream dlq purge orders.created.dlq --confirm` empties the topic and reports 0 messages.
