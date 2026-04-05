# Phase 5 — Consumer Groups

**Goal**: Manage consumer groups — inspect membership, view per-partition lag, reset/seek offsets,
and watch a live lag dashboard that updates in real time.

**Estimated effort**: 3 days  
**Prerequisite**: Phase 2 (topics) and Phase 3 (produce/consume at a basic level).

---

## Command Tree

```
beep-stream cg list                              List all consumer groups
beep-stream cg describe    <group>               Members, topics, per-partition lag
beep-stream cg delete      <group>  [--confirm]  Remove group and all offsets
beep-stream cg reset       <group>  <topic>  [--to earliest|latest|offset-<n>|datetime-<iso8601>]
beep-stream cg seek        <group>  <topic>  --partition <n>  --offset <n>
beep-stream cg lag         <group>  [--topic <name>]          Single-shot lag table
beep-stream cg watch       [<group>]                          Live refreshing lag dashboard
beep-stream cg members     <group>                            Current active member list
```

REPL short forms: `cg list`, `cg watch`, `cg lag <group>`, etc.

---

## Command Details

### `cg list`

```
Consumer Groups (4)
┌──────────────────────────┬────────┬──────────────────────┬───────────────────────────┐
│ Group ID                 │ State  │ Topics               │ Total Lag                 │
├──────────────────────────┼────────┼──────────────────────┼───────────────────────────┤
│ payment-processor        │ Stable │ orders.created       │      20                   │
│ notification-service     │ Stable │ orders.created       │       0 ✓                 │
│ analytics-ingestion      │ Stable │ orders.created       │    5823 ⚠                 │
│ audit-archiver           │ Empty  │ —                    │       0                   │
└──────────────────────────┴────────┴──────────────────────┴───────────────────────────┘
```

### `cg describe <group>`

```
Group: payment-processor   State: Stable
Members: 2 active

Member: consumer-1  (host: 10.0.0.5)
  Assignment: orders.created[0], orders.created[1]

Member: consumer-2  (host: 10.0.0.6)
  Assignment: orders.created[2], orders.created[3]

Partition Offsets
┌───────────────────────┬───────────┬────────────┬───────────┬─────────┬──────────────┐
│ Topic                 │ Partition │ HWM        │ Committed │ Lag     │ Consumer     │
├───────────────────────┼───────────┼────────────┼───────────┼─────────┼──────────────┤
│ orders.created        │     0     │  10482     │  10480    │    2    │ consumer-1   │
│ orders.created        │     1     │   9881     │   9870    │   11 ⚠  │ consumer-1   │
│ orders.created        │     2     │  11204     │  11204    │    0 ✓  │ consumer-2   │
│ orders.created        │     3     │   8997     │   8990    │    7    │ consumer-2   │
└───────────────────────┴───────────┴────────────┴───────────┴─────────┴──────────────┘
Total lag: 20
```

### `cg reset <group> <topic>`

Seeks committed offsets for every partition of the given topic:

| `--to` value | Resulting offset |
|---|---|
| `earliest` | 0 (or oldest available) |
| `latest` | HWM (next message position) |
| `offset-1234` | Exactly 1234 |
| `datetime-2026-03-01T00:00:00Z` | First offset at or after timestamp |

Prints the before → after per partition table and requires `--confirm` (or interactive prompt).

### `cg seek <group> <topic> --partition n --offset n`

Fine-grained single-partition seek. Useful for replay without affecting other partitions.

### `cg lag <group>`

Single-shot snapshot of total lag across all topics and partitions.
Machine-readable with `--format json` or `--format csv`.

### `cg watch [<group>]`

Live Spectre `Live` rendering loop that refreshes every second:

```
Consumer Group Lag Dashboard  ↻ refreshes every 1s   Ctrl-C to stop

┌──────────────────────┬─────────────────────────────────────────────────────────┐
│ payment-processor    │  orders.created [0]: 2  [1]: 11  [2]: 0  [3]: 7  = 20  │
│ notification-service │  orders.created [0]: 0  [1]: 0   [2]: 0  [3]: 0  = 0 ✓ │
│ analytics-ingestion  │  orders.created [0]: 823 [1]: 1241 [2]: 944 ...  = 5823 ⚠│
└──────────────────────┴─────────────────────────────────────────────────────────┘
Last updated: 2026-03-24 13:42:01 UTC
```

Colour coding:
- Green `✓` — lag = 0
- Yellow `⚠` — lag 1–100
- Red `⚠⚠` — lag > 100

If a specific `<group>` is passed, show only that group with per-partition row detail (more space for a focused view).

### `cg members <group>`

```
Active members of [payment-processor]
┌──────────────────┬──────────────────┬─────────────────────────────────┬───────────────────────┐
│ Member ID        │ Client ID        │ Assignment                      │ Session Timeout (ms)  │
├──────────────────┼──────────────────┼─────────────────────────────────┼───────────────────────┤
│ consumer-1-abc   │ payment-svc-1    │ orders.created[0], [1]          │ 30000                 │
│ consumer-2-def   │ payment-svc-2    │ orders.created[2], [3]          │ 30000                 │
└──────────────────┴──────────────────┴─────────────────────────────────┴───────────────────────┘
```

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Commands/ConsumerGroup/CgListCommand.cs` | All groups list |
| `Commands/ConsumerGroup/CgDescribeCommand.cs` | Members + per-partition detail |
| `Commands/ConsumerGroup/CgDeleteCommand.cs` | Remove group + offsets |
| `Commands/ConsumerGroup/CgResetCommand.cs` | Bulk offset reset |
| `Commands/ConsumerGroup/CgSeekCommand.cs` | Single-partition seek |
| `Commands/ConsumerGroup/CgLagCommand.cs` | Single-shot lag table |
| `Commands/ConsumerGroup/CgWatchCommand.cs` | Live lag dashboard loop |
| `Commands/ConsumerGroup/CgMembersCommand.cs` | Active member list |
| `Services/LagCalculatorService.cs` | HWM − committed per partition |
| `Rendering/LagDashboardRenderer.cs` | Spectre Live table + colour rules |

---

## `Services/LagCalculatorService.cs`

```csharp
public sealed record PartitionLag(
    string TopicName,
    int    Partition,
    long   Hwm,
    long   Committed,
    long   Lag);

public sealed class LagCalculatorService
{
    private readonly IStorageProvider _storage;

    public async Task<IReadOnlyList<PartitionLag>> ComputeAsync(
        string groupId,
        CancellationToken ct)
    {
        var offsets = await _storage.GetConsumerGroupOffsetsAsync(groupId, ct);
        var results = new List<PartitionLag>();

        foreach (var entry in offsets)
        {
            var hwm = await _storage.GetHighWaterMarkAsync(entry.TopicName, entry.Partition, ct);
            results.Add(new PartitionLag(
                entry.TopicName, entry.Partition,
                hwm, entry.CommittedOffset, hwm - entry.CommittedOffset));
        }

        return results;
    }
}
```

---

## Deliverables Checklist

- [ ] `Commands/ConsumerGroup/CgListCommand.cs`
- [ ] `Commands/ConsumerGroup/CgDescribeCommand.cs`
- [ ] `Commands/ConsumerGroup/CgDeleteCommand.cs`
- [ ] `Commands/ConsumerGroup/CgResetCommand.cs`
- [ ] `Commands/ConsumerGroup/CgSeekCommand.cs`
- [ ] `Commands/ConsumerGroup/CgLagCommand.cs`
- [ ] `Commands/ConsumerGroup/CgWatchCommand.cs`
- [ ] `Commands/ConsumerGroup/CgMembersCommand.cs`
- [ ] `Services/LagCalculatorService.cs`
- [ ] `Rendering/LagDashboardRenderer.cs`
- [ ] All 8 commands registered under `cg` branch in root `CommandApp`

---

## Acceptance Criteria

1. `beep-stream cg list` shows all known groups in a Spectre table.
2. `beep-stream cg describe payment-processor` shows per-partition lag table.
3. `beep-stream cg reset payment-processor orders.created --to earliest --confirm` sets all offsets to 0.
4. `beep-stream cg watch` refreshes the dashboard every second and exits cleanly on Ctrl-C.
5. `beep-stream cg lag payment-processor --format json` returns valid JSON with `lag` field per partition.
6. `beep-stream cg seek payment-processor orders.created --partition 1 --offset 5000` sets only partition 1.
7. Lag of 0 renders green; lag > 100 renders red in the watch dashboard.
