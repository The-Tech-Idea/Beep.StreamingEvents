# Phase 2 — Topic Management

**Goal**: Full CRUD + inspection of topics, partitions, and retention.
Topics are the primary data plane concept — every other feature depends on them.

**Estimated effort**: 3 days  
**Prerequisite**: Phase 1 complete — `IBeepStreamNode` is startable and `IStorageProvider` is reachable.

---

## Command Tree

```
beep-stream topic create  <name> [options]
beep-stream topic list
beep-stream topic describe <name>
beep-stream topic delete  <name>  [--confirm]
beep-stream topic alter   <name>  [options]
beep-stream topic purge   <name>  [--confirm]
beep-stream topic offsets <name>  [--group <group>]
beep-stream topic import  <file>
beep-stream topic export  [--output <file>]
```

REPL aliases: `t create`, `t list`, `t describe <name>`, etc.

---

## Command Details

### `topic create <name>`

```
--partitions   <n>     Number of partitions (default: 1)
--replication  <n>     Replication factor (default: 1)
--retention-ms <ms>    Message retention in ms (default: 604800000 = 7 days, 0 = infinite)
--config "k=v,k2=v2"  Arbitrary topic-level config key-value pairs
```

Calls `IStorageProvider.CreateTopicAsync(TopicDefinition, ct)`.
Prints confirmation panel on success.

### `topic list`

Renders a table of all topics:

```
Topics (5)
┌───────────────────────┬────────────┬─────────────┬──────────────────┐
│ Name                  │ Partitions │ Replication │ Retention        │
├───────────────────────┼────────────┼─────────────┼──────────────────┤
│ orders.created        │     4      │      1      │ 7 days           │
│ payments.processed    │     2      │      1      │ 7 days           │
│ notifications.sent    │     1      │      1      │ ∞ (infinite)     │
│ audit.events          │     2      │      2      │ 30 days          │
│ dead.letters          │     1      │      1      │ 14 days          │
└───────────────────────┴────────────┴─────────────┴──────────────────┘
```

### `topic describe <name>`

Extended detail including per-partition offset ranges:

```
Topic: orders.created
  Partitions   : 4
  Replication  : 1
  Retention    : 7 days (604800000 ms)

Partition Details
┌───────────┬──────────────┬──────────────┬──────────────┬─────────────┐
│ Partition │ Leader Node  │ First Offset │ Last Offset  │ Message Ct  │
├───────────┼──────────────┼──────────────┼──────────────┼─────────────┤
│     0     │ node-01      │     0        │    10482     │   10483     │
│     1     │ node-01      │     0        │     9881     │    9882     │
│     2     │ node-01      │     0        │    11204     │   11205     │
│     3     │ node-01      │     0        │     8997     │    8998     │
└───────────┴──────────────┴──────────────┴──────────────┴─────────────┘
```

### `topic delete <name>`

Requires `--confirm` flag (or interactive prompt in REPL).  
Calls `IStorageProvider.DeleteTopicAsync`.

### `topic alter <name>`

```
--partitions  <n>    Increase partition count (cannot decrease)
--retention-ms <ms>  Update retention
--config "k=v"       Update one or more config keys
```

Note: partition count changes trigger a rebalance warning if cluster mode is active.

### `topic purge <name>`

Deletes all messages from every partition but keeps the topic definition.  
Implementation: delete + recreate the partition streams.

### `topic offsets <name>`

Shows per-partition committed offsets for a consumer group:

```
beep-stream topic offsets orders.created --group payment-processor

Offsets for [orders.created] — group: payment-processor
┌───────────┬────────────┬───────────┬─────────┐
│ Partition │ HWM        │ Committed │ Lag     │
├───────────┼────────────┼───────────┼─────────┤
│     0     │ 10482      │ 10480     │    2    │
│     1     │  9881      │  9870     │   11 ⚠  │
│     2     │ 11204      │ 11204     │    0 ✓  │
│     3     │  8997      │  8990     │    7    │
└───────────┴────────────┴───────────┴─────────┘
Total lag: 20
```

If `--group` is omitted, shows HWM only (no committed/lag columns).

### `topic import <file>`

Reads a YAML or JSON topic definition file and creates all listed topics (idempotent — skips
topics that already exist unless `--overwrite` is set).

### `topic export [--output <file>]`

Serialises all current topics to YAML (default) or JSON (`--format json`).  
Writes to stdout or `--output <file>`.

---

## Topic Definition File Format

```yaml
# topics.yaml
topics:
  - name: orders.created
    partitions: 4
    replicationFactor: 1
    retentionMs: 604800000
    config:
      cleanup.policy: delete

  - name: payments.processed
    partitions: 2
    replicationFactor: 1
    retentionMs: 604800000

  - name: notifications.sent
    partitions: 1
    replicationFactor: 1
    retentionMs: 0
```

JSON equivalent is also accepted (both for import and export).

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Commands/Topic/TopicCreateCommand.cs` | Parse flags → `CreateTopicAsync` |
| `Commands/Topic/TopicListCommand.cs` | `ListTopicsAsync` → table |
| `Commands/Topic/TopicDescribeCommand.cs` | Per-partition detail table |
| `Commands/Topic/TopicDeleteCommand.cs` | Confirm + `DeleteTopicAsync` |
| `Commands/Topic/TopicAlterCommand.cs` | Mutate topic definition |
| `Commands/Topic/TopicPurgeCommand.cs` | Delete messages, keep topic |
| `Commands/Topic/TopicOffsetsCommand.cs` | HWM + committed offset lag table |
| `Commands/Topic/TopicImportCommand.cs` | YAML/JSON → bulk `CreateTopicAsync` |
| `Commands/Topic/TopicExportCommand.cs` | `ListTopicsAsync` → YAML/JSON |
| `Rendering/TopicTableRenderer.cs` | All Spectre table builders for topics |
| `Models/TopicDefinitionFile.cs` | `TopicFileEntry` POCO + YAML/JSON deserialise |

---

## `Models/TopicDefinitionFile.cs`

```csharp
public sealed class TopicDefinitionFile
{
    public List<TopicFileEntry> Topics { get; set; } = new();
}

public sealed class TopicFileEntry
{
    public string Name            { get; set; } = string.Empty;
    public int    Partitions      { get; set; } = 1;
    public int    ReplicationFactor { get; set; } = 1;
    public long   RetentionMs     { get; set; } = 604_800_000;
    public Dictionary<string, string>? Config { get; set; }
}
```

YAML deserialisation uses `YamlDotNet` (add to csproj); JSON uses `System.Text.Json`.

---

## Deliverables Checklist

- [ ] `Commands/Topic/TopicCreateCommand.cs`
- [ ] `Commands/Topic/TopicListCommand.cs`
- [ ] `Commands/Topic/TopicDescribeCommand.cs`
- [ ] `Commands/Topic/TopicDeleteCommand.cs`
- [ ] `Commands/Topic/TopicAlterCommand.cs`
- [ ] `Commands/Topic/TopicPurgeCommand.cs`
- [ ] `Commands/Topic/TopicOffsetsCommand.cs`
- [ ] `Commands/Topic/TopicImportCommand.cs`
- [ ] `Commands/Topic/TopicExportCommand.cs`
- [ ] `Rendering/TopicTableRenderer.cs`
- [ ] `Models/TopicDefinitionFile.cs`
- [ ] `YamlDotNet` package added to csproj
- [ ] All 9 commands registered in root `CommandApp` under `topic` branch

---

## Acceptance Criteria

1. `beep-stream topic create orders.created --partitions 4` creates the topic and exits 0.
2. `beep-stream topic list --format json` returns valid JSON array.
3. `beep-stream topic describe orders.created` shows 4 partition rows.
4. `beep-stream topic delete orders.created --confirm` removes the topic.
5. `beep-stream topic import topics.yaml` creates all topics idempotently (re-run = no error).
6. `beep-stream topic export | beep-stream topic import --stdin` is a round-trip no-op.
7. `beep-stream topic offsets orders.created --group g` shows lag per partition.
