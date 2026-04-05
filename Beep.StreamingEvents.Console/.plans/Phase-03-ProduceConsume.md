# Phase 3 — Producer & Consumer CLI

**Goal**: Send and receive messages from the terminal — for smoke-testing, load injection, and replay.

**Estimated effort**: 4 days  
**Prerequisite**: Phase 2 complete — at least one live topic exists and `IStorageProvider` produces/consumes.

---

## Command Tree

### `produce`

```
beep-stream produce <topic> <message>
beep-stream produce <topic> --file   <path>
beep-stream produce <topic> --stdin
beep-stream produce <topic> --count  <n>  --rate <msgs-per-sec>
beep-stream produce <topic> --partition   <n>
beep-stream produce <topic> --key         <partitionKey>
beep-stream produce <topic> --headers     "k=v,k2=v2"
beep-stream produce <topic> --event-type  <type>
beep-stream produce <topic> --content-type application/json
beep-stream produce <topic> --idempotent
beep-stream produce <topic> --correlation-id <id>
```

### `consume`

```
beep-stream consume <topic>
beep-stream consume <topic> --group         <groupName>
beep-stream consume <topic> --from-beginning
beep-stream consume <topic> --from-offset   <n>
beep-stream consume <topic> --partition     <n>
beep-stream consume <topic> --max           <n>        Stop after N messages
beep-stream consume <topic> --format        [raw|json|hex|table]
beep-stream consume <topic> --filter        "header.k=value"
beep-stream consume <topic> --timeout       <duration> e.g. 10s, 1m
beep-stream consume <topic> --commit        Auto-commit offsets after read
beep-stream consume <topic> --no-color      Plain output (for pipes)
```

---

## Produce: Single Message

```
beep-stream produce orders.created '{"orderId":"abc","amount":99.99}'
```

Output:
```
✓  Message produced to [orders.created] partition 2 at offset 10483
   Event ID  : 4f3a1b2c-...
   Timestamp : 2026-03-24 13:42:01 UTC
```

---

## Produce: From File

Binary-safe: reads raw bytes, respects `--content-type`.

```
beep-stream produce orders.created --file ./payload.json --event-type OrderCreated
```

---

## Produce: From Stdin (pipeline-friendly)

Reads one JSON object per line (NDJSON):

```bash
cat events.ndjson | beep-stream produce orders.created --stdin --event-type OrderCreated
```

Output (one confirmation line per message, or suppressed with `--quiet`):
```
✓ offset 10483
✓ offset 10484
✓ offset 10485
```

---

## Produce: Load Generator

```
beep-stream produce orders.created --count 10000 --rate 500
```

Generates synthetic JSON messages at the specified rate using a `PeriodicTimer` loop.  
Renders a Spectre live progress display:

```
Producing to [orders.created]
  ████████████████░░░░░░░ 7040/10000  512 msg/s  ETA: 00:00:05
  Total produced  : 7040
  Errors          : 0
  Elapsed         : 00:00:13
```

Rate limiting: a token-bucket or simple `await Task.Delay(1000/rate)` per batch.  
Template for generated messages:

```json
{
  "eventId"    : "{{guid}}",
  "orderId"    : "ORD-{{seq}}",
  "customerId" : "CUST-{{rand:1000}}",
  "amount"     : {{rand:10000}},
  "timestamp"  : "{{now:O}}"
}
```

Template tokens resolved at runtime: `{{guid}}`, `{{seq}}` (auto-increment), `{{rand:N}}`, `{{now:format}}`.

---

## Consume: Live Tail

Default mode — streams messages to stdout until Ctrl-C or `--max`/`--timeout` reached.

```
beep-stream consume orders.created --format table
```

Output (Spectre live table, refreshes as messages arrive):
```
Consuming from [orders.created] — all partitions — Ctrl-C to stop

┌──────────┬───────────┬────────┬─────────────────────┬─────────────────────────────┐
│ Offset   │ Partition │ Key    │ Timestamp           │ Payload (truncated 120ch)   │
├──────────┼───────────┼────────┼─────────────────────┼─────────────────────────────┤
│ 10483    │     2     │ abc    │ 2026-03-24 13:42:01 │ {"orderId":"abc","amount":… │
│ 10484    │     0     │ def    │ 2026-03-24 13:42:01 │ {"orderId":"def","amount":… │
└──────────┴───────────┴────────┴─────────────────────┴─────────────────────────────┘
Received: 2 messages
```

With `--format raw`: prints raw payload bytes / string, no decoration.  
With `--format json`: one JSON object per line (NDJSON, pipe-safe).  
With `--format hex`: hex dump of raw payload bytes.

---

## Header Filter

`--filter "eventType=OrderCreated"` compares against message headers (case-insensitive key match).  
Multiple filters are ANDed:

```
beep-stream consume orders.created --filter "eventType=OrderCreated" --filter "region=EU"
```

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Commands/Produce/ProduceCommand.cs` | All produce flags, dispatch to service |
| `Commands/Consume/ConsumeCommand.cs` | All consume flags, live tail loop |
| `Services/LoadGeneratorService.cs` | Rate-limited burst producer with Spectre progress |
| `Services/MessageTemplateEngine.cs` | Template token substitution for load gen |
| `Rendering/MessageRenderer.cs` | raw / json / hex / table output formatters |
| `Rendering/ProduceProgressRenderer.cs` | Spectre live progress panel |

---

## `Services/LoadGeneratorService.cs`

```csharp
public sealed class LoadGeneratorService
{
    public async Task RunAsync(
        IStorageProvider storage,
        string topicName,
        int count,
        int ratePerSecond,
        string? template,
        IProgress<LoadGenProgress> progress,
        CancellationToken ct)
    {
        int produced = 0;
        int batchSize = Math.Max(1, ratePerSecond / 10);   // 10 batches per second
        int delayMs   = 1000 / 10;

        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(delayMs));
        while (produced < count && await timer.WaitForNextTickAsync(ct))
        {
            for (int i = 0; i < batchSize && produced < count; i++, produced++)
            {
                var msg = BuildMessage(template, produced);
                await storage.ProduceAsync(topicName, ComputePartition(msg, partitionCount), msg, ct);
            }
            progress.Report(new LoadGenProgress(produced, count));
        }
    }
}
```

---

## `Rendering/MessageRenderer.cs`

```csharp
public static class MessageRenderer
{
    public static void RenderRaw(ConsumeResult result)    { ... }
    public static void RenderJson(ConsumeResult result)   { ... }  // NDJSON
    public static void RenderHex(ConsumeResult result)    { ... }  // xxd-style
    public static Table BuildRow(ConsumeResult result)    { ... }  // Spectre row
}
```

---

## Deliverables Checklist

- [ ] `Commands/Produce/ProduceCommand.cs` — all produce flags
- [ ] `Commands/Consume/ConsumeCommand.cs` — all consume flags + live tail loop
- [ ] `Services/LoadGeneratorService.cs` — rate-limited burst producer
- [ ] `Services/MessageTemplateEngine.cs` — `{{guid}}`, `{{seq}}`, `{{rand}}`, `{{now}}`
- [ ] `Rendering/MessageRenderer.cs` — raw/json/hex/table
- [ ] `Rendering/ProduceProgressRenderer.cs` — Spectre live panel
- [ ] Both commands registered in root `CommandApp`

---

## Acceptance Criteria

1. `beep-stream produce orders.created '{"x":1}'` prints offset and exits 0.
2. `echo '{"x":1}' | beep-stream produce orders.created --stdin --quiet` exits 0, no output.
3. `beep-stream produce orders.created --count 100 --rate 50` completes in ~2 s.
4. `beep-stream consume orders.created --max 5 --format json` prints exactly 5 NDJSON lines.
5. `beep-stream consume orders.created --from-beginning --max 1 --format raw` prints raw body.
6. `beep-stream consume orders.created --timeout 3s` exits cleanly after 3 seconds of silence.
7. `--no-color` disables all Spectre markup; output is plain ASCII (for CI log capture).
