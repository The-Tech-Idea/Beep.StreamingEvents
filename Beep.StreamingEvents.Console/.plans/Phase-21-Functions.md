# Phase 21 — Functions (R3)

**Goal**: Deploy, manage, and monitor serverless stream-processing functions (map, filter,
aggregate, join) from the CLI.

**Estimated effort**: 3 days
**Prerequisite**: Phase 0 (DI), Phase 2 (topics). `IStreamingAdminService` Function methods
must be available in the engine.

---

## R3 Service Methods Used

From `IStreamingAdminService`:
```csharp
ListFunctionsAsync()                                     → IReadOnlyList<FunctionSummaryDto>
GetFunctionStatusAsync(string functionName)              → FunctionDetailDto
DeployFunctionAsync(DeployFunctionViewModel)              → FunctionSummaryDto
StartFunctionAsync(string functionName)                   → bool
StopFunctionAsync(string functionName)                    → bool
PauseFunctionAsync(string functionName)                   → bool
ResumeFunctionAsync(string functionName)                  → bool
DeleteFunctionAsync(string functionName)                  → bool
```

---

## Command Tree

```
beep-stream function list                             All deployed functions + status
beep-stream function status <name>                    Detailed function info + metrics
beep-stream function deploy <name> [options]          Deploy a new function
    --input <topic>  --output <topic>  --dead-letter <topic>
    --type <Map|Filter|Aggregate|Join|Custom>
    --parallelism <n>  --class <className>  --expression <expr>
    --key-expr <expr>  --aggregate-expr <expr>
    --window-type <Tumbling|Sliding|Session>  --window-size <duration>
    --window-slide <duration>  --window-gap <duration>  --window-grace <duration>
    --join-topic <topic>  --join-type <Inner|Left|Right>
    --join-left-key <expr>  --join-right-key <expr>  --join-window <duration>
    --max-retries <n>  --props "k=v,..."
beep-stream function start   <name>                   Start a stopped function
beep-stream function stop    <name>                   Stop a running function
beep-stream function pause   <name>                   Pause processing
beep-stream function resume  <name>                   Resume processing
beep-stream function delete  <name>  [--confirm]      Remove function deployment
```

REPL aliases: `function list`, `function status <name>`, `function deploy ...`, etc.

---

## Command Details

### `function list`

```
Functions (4)
┌─────────────────┬───────────┬──────────┬──────────────────┬──────────────────┬─────┬──────────┬────────┐
│ Name            │ Type      │ Status   │ Input            │ Output           │ ∥   │ Processed│ Errors │
├─────────────────┼───────────┼──────────┼──────────────────┼──────────────────┼─────┼──────────┼────────┤
│ enrich-orders   │ Map       │ ✓ Running│ orders.created   │ orders.enriched  │ 4   │ 152,340  │ 12     │
│ filter-high-val │ Filter    │ ✓ Running│ orders.enriched  │ high_value       │ 2   │ 152,340  │ 0      │
│ daily-totals    │ Aggregate │ ✓ Running│ orders.enriched  │ daily_report     │ 1   │ 152,340  │ 0      │
│ order-payment   │ Join      │ ‖ Paused │ orders.created   │ order_payment    │ 2   │ 80,100   │ 3      │
└─────────────────┴───────────┴──────────┴──────────────────┴──────────────────┴─────┴──────────┴────────┘
```

### `function status <name>`

```
Function: enrich-orders
  Type          : Map
  Status        : ✓ Running
  Input Topic   : orders.created
  Output Topic  : orders.enriched
  Dead Letter   : orders.dlq
  Parallelism   : 4
  Class         : OrderEnricher
  Expression    : —
  Processed     : 152,340
  Errors        : 12
  Last Error    : "NullReferenceException at line 42"
  Properties    : enrichment.source=product-catalog, cache.ttl=300
```

### `function deploy <name>` (Filter example)

```
beep-stream function deploy filter-high-val \
    --input orders.enriched --output high_value \
    --type Filter --expression "amount > 1000" --parallelism 2

✓ Function 'filter-high-val' deployed  (Filter · orders.enriched → high_value · 2 tasks)
```

### `function deploy <name>` (Aggregate with window)

```
beep-stream function deploy daily-totals \
    --input orders.enriched --output daily_report \
    --type Aggregate --key-expr "date(timestamp)" \
    --aggregate-expr "SUM(amount)" \
    --window-type Tumbling --window-size 24h

✓ Function 'daily-totals' deployed  (Aggregate · Tumbling 24h · orders.enriched → daily_report)
```

---

## Deliverables

- [ ] `Commands/Function/FunctionListCommand.cs`
- [ ] `Commands/Function/FunctionStatusCommand.cs`
- [ ] `Commands/Function/FunctionDeployCommand.cs`
- [ ] `Commands/Function/FunctionStartCommand.cs`
- [ ] `Commands/Function/FunctionStopCommand.cs`
- [ ] `Commands/Function/FunctionPauseCommand.cs`
- [ ] `Commands/Function/FunctionResumeCommand.cs`
- [ ] `Commands/Function/FunctionDeleteCommand.cs`
- [ ] `Rendering/FunctionTableRenderer.cs`
- [ ] `Rendering/FunctionDetailRenderer.cs`
- [ ] Register `function` branch in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`
