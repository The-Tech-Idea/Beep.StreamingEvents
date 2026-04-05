# Phase 20 — Query / BeepQL Console (R3)

**Goal**: Execute ad-hoc BeepQL queries against streaming topics, view execution plans, and
manage continuous (persistent) queries — all from the CLI.

**Estimated effort**: 3 days
**Prerequisite**: Phase 0 (DI), Phase 2 (topics). `IStreamingAdminService` Query methods
must be available in the engine.

---

## R3 Service Methods Used

From `IStreamingAdminService`:
```csharp
ExecuteQueryAsync(string ql)                             → QueryResultDto
ExplainQueryAsync(string ql)                             → ExecutionPlanDto
ListContinuousQueriesAsync()                             → IReadOnlyList<ContinuousQueryDto>
DropContinuousQueryAsync(string name)                    → bool
```

---

## Command Tree

```
beep-stream query "<ql-expression>"                   Execute a one-shot BeepQL query
beep-stream query --explain "<ql-expression>"         Show execution plan without running
beep-stream query --interactive                       Open interactive BeepQL REPL
beep-stream query continuous list                     All registered continuous queries
beep-stream query continuous drop <name>  [--confirm] Remove a continuous query
```

REPL aliases: `query "SELECT ..."`, `query --explain "..."`, `query continuous list`, etc.

---

## Command Details

### `query "<expression>"`

Executes the query and renders results as a table:
```
beep-stream query "SELECT * FROM orders.created WHERE amount > 100 LIMIT 10"

┌───────────┬────────────────┬───────────────────────────────────────────────┐
│ Partition │ Key            │ Value                                         │
├───────────┼────────────────┼───────────────────────────────────────────────┤
│ 0         │ order-123      │ {"orderId":"123","amount":150.00,"..."}       │
│ 2         │ order-456      │ {"orderId":"456","amount":299.99,"..."}       │
│ 0         │ order-789      │ {"orderId":"789","amount":100.50,"..."}       │
└───────────┴────────────────┴───────────────────────────────────────────────┘
(3 rows · 14 ms · mode: Snapshot)
```

Error case:
```
✗ Query failed: Unknown topic 'nonexistent' (18 ms)
```

### `query --explain "<expression>"`

```
beep-stream query --explain "SELECT * FROM orders.created WHERE amount > 100"

Execution Plan
┌──────┬───────────────────────────────────────┬──────────┐
│ Step │ Operation                             │ Est Cost │
├──────┼───────────────────────────────────────┼──────────┤
│ 1    │ TopicScan(orders.created)             │ 0.80     │
│ 2    │ Filter(amount > 100)                  │ 0.10     │
│ 3    │ Projection(*)                         │ 0.01     │
└──────┴───────────────────────────────────────┴──────────┘
```

### `query --interactive` (BeepQL REPL)

A nested REPL within the main REPL or as a standalone mode:
```
╔══════════════════════════════════════════╗
║  BeepQL Console  v1.0.0                  ║
║  Type SQL-like queries · Ctrl-C to exit  ║
╚══════════════════════════════════════════╝

beepql> SELECT COUNT(*) FROM orders.created
┌───────────┐
│ count     │
├───────────┤
│ 40,568    │
└───────────┘
(1 row · 8 ms)

beepql> CREATE CONTINUOUS QUERY high_value AS SELECT * FROM orders.created WHERE amount > 1000 INTO high_value_orders
✓ Continuous query 'high_value' created → output: high_value_orders

beepql> .quit
```

### `query continuous list`

```
Continuous Queries (2)
┌───────────────┬────────────────────────────────────────────┬──────────┬──────────────────┬──────────┐
│ Name          │ Query                                      │ Kind     │ Output Topic     │ Status   │
├───────────────┼────────────────────────────────────────────┼──────────┼──────────────────┼──────────┤
│ high_value    │ SELECT * FROM orders WHERE amount > 1000   │ Filter   │ high_value_orders│ Running  │
│ daily_summary │ SELECT COUNT(*) FROM orders GROUP BY day   │ Aggregate│ daily_report     │ Running  │
└───────────────┴────────────────────────────────────────────┴──────────┴──────────────────┴──────────┘
```

---

## Deliverables

- [ ] `Commands/Query/QueryExecuteCommand.cs`
- [ ] `Commands/Query/QueryExplainCommand.cs`
- [ ] `Commands/Query/QueryInteractiveCommand.cs`
- [ ] `Commands/Query/ContinuousQueryListCommand.cs`
- [ ] `Commands/Query/ContinuousQueryDropCommand.cs`
- [ ] `Rendering/QueryResultRenderer.cs`
- [ ] `Rendering/ExecutionPlanRenderer.cs`
- [ ] Register `query` branch in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`
