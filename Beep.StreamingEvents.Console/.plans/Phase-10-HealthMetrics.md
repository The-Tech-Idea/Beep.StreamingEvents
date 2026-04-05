# Phase 10 — Health, Metrics & Observability

**Goal**: Real-time health checks, a continuously-refreshing metrics dashboard, Prometheus
text-format export, and an optional HTTP `/metrics` endpoint — fully cross-platform.

**Estimated effort**: 3 days  
**Prerequisite**: Phase 1 (node lifecycle). Metrics accumulate from Phase 2 onwards.
`IConsumerLagMonitor` and basic `IBeepStreamNode` health properties must be available.

---

## Command Tree

```
beep-stream health                              Current node + component health
beep-stream health --watch                      Refresh every 5 s until Ctrl-C
beep-stream metrics                             Snapshot of all counters/gauges
beep-stream metrics --watch                     Live refreshing metrics dashboard
beep-stream metrics --format prometheus         Prometheus text output (stdout)
beep-stream metrics --format json               JSON object output
beep-stream metrics export --output <file>      Dump snapshot to file
beep-stream metrics serve [--port 9090]         Start inline HTTP /metrics endpoint
```

REPL aliases: `health`, `metrics`, `metrics watch`, etc.

---

## `health` — Component Health Table

Checks all registered health contributors and renders a coloured table:

```
Node Health — node-01  ● Healthy  (checked at 2026-03-24 13:42:05 UTC)

┌──────────────────────────────┬────────────┬───────────────────────────────────────┐
│ Component                    │ Status     │ Detail                                │
├──────────────────────────────┼────────────┼───────────────────────────────────────┤
│ Storage (sqlite)             │ ✓ Healthy  │ ping 2ms                              │
│ Stream Engine                │ ✓ Healthy  │ 5 topics, 9 partitions                │
│ Consumer Groups              │ ✓ Healthy  │ 4 groups, total lag 27               │
│ DLQ                          │ ⚠ Warning  │ 42 unprocessed dead letters           │
│ Saga Engine                  │ ✓ Healthy  │ 8 active, 12 failed (auto-retry on)  │
│ Outbox                       │ ✓ Healthy  │ 6 pending, oldest 2m                 │
│ Schema Registry              │ ✓ Healthy  │ 7 subjects registered                │
│ Cluster                      │ ✓ Healthy  │ 3/3 nodes reachable                  │
│ Memory Usage                 │ ✓ Healthy  │ 48 MB / 256 MB limit                 │
│ Disk Usage                   │ ⚠ Warning  │ /data: 78% full                      │
└──────────────────────────────┴────────────┴───────────────────────────────────────┘
Overall: ⚠ Degraded  (2 warnings)
```

With `--watch`: auto-refreshes using `AnsiConsole.Live`. Interval configurable via `--interval <s>` (default: 5).

Exit codes:
- `0` — all Healthy
- `1` — at least one Warning
- `2` — at least one Unhealthy

Useful for shell scripts and container `HEALTHCHECK`:
```dockerfile
HEALTHCHECK CMD dotnet beep-stream.dll health --format json || exit 1
```

---

## `metrics` — Metrics Snapshot

Default format is a Spectre table split by category:

```
Metrics Snapshot — node-01   (2026-03-24 13:42:10 UTC)

Throughput
  messages.produced.total       :  1,204,033
  messages.consumed.total       :  1,203,996
  messages.produced.per.sec     :        512
  messages.consumed.per.sec     :        511

Storage
  storage.writes.total          :  1,204,033
  storage.reads.total           :  1,203,996
  storage.write.latency.p99.ms  :          4
  storage.read.latency.p99.ms   :          2
  storage.size.bytes            :    201,326,592

Consumer Lag
  consumer.lag.total            :         27
  consumer.lag.max.partition    :         11 (orders.created[1] / payment-processor)

Dead Letters
  dlq.messages.total            :         42
  dlq.messages.today            :          3

Sagas
  saga.active.count             :          8
  saga.failed.count             :         12
  saga.completed.today          :        104

System
  process.cpu.percent           :        1.8
  process.memory.mb             :         48
  process.uptime.seconds        :       8073
  gc.collections.gen2           :          4
```

---

## Prometheus Text Format Export

`--format prometheus` outputs MIME `text/plain; version=0.0.4` to stdout:

```
# HELP beep_messages_produced_total Total messages produced
# TYPE beep_messages_produced_total counter
beep_messages_produced_total{node="node-01"} 1204033

# HELP beep_consumer_lag_total Total consumer lag across all groups
# TYPE beep_consumer_lag_total gauge
beep_consumer_lag_total{node="node-01"} 27

# HELP beep_storage_write_latency_p99_ms P99 write latency in ms
# TYPE beep_storage_write_latency_p99_ms gauge
beep_storage_write_latency_p99_ms{node="node-01",provider="sqlite"} 4

# HELP beep_process_memory_bytes RSS memory in bytes
# TYPE beep_process_memory_bytes gauge
beep_process_memory_bytes{node="node-01"} 50331648
```

Labels: always include `node=<nodeId>`. For consumer metrics, also `group=...` and `topic=...`.

---

## Inline HTTP Metrics Server (`metrics serve`)

Starts a lightweight `HttpListener` on the requested port (default 9090) with a single route:

```
GET /metrics     → Prometheus text format
GET /health      → JSON health summary
```

Runs indefinitely until Ctrl-C.

```
beep-stream metrics serve --port 9090

✓ Metrics server started
  http://0.0.0.0:9090/metrics  (Prometheus)
  http://0.0.0.0:9090/health   (JSON)
  Ctrl-C to stop
```

Implementation: thin `Task.Run(() => HttpListener loop)` — no ASP.NET dependency.

---

## Health Contributors

Register via DI — each class handles one component:

| Class | Checks |
|---|---|
| `StorageHealthContributor` | Ping round-trip, schema version |
| `StreamEngineHealthContributor` | Topic + partition counts |
| `ConsumerGroupHealthContributor` | Total lag (warn if > threshold) |
| `DlqHealthContributor` | Pending count (warn if > 0) |
| `SagaHealthContributor` | Active / failed counts |
| `OutboxHealthContributor` | Pending count + oldest entry age |
| `ClusterHealthContributor` | Node reachability |
| `SystemHealthContributor` | Memory, disk, CPU |

All implement `IHealthContributor`:
```csharp
public interface IHealthContributor
{
    string Name { get; }
    Task<HealthCheckResult> CheckAsync(CancellationToken ct);
}

public sealed record HealthCheckResult(
    HealthStatus Status,   // Healthy | Warning | Unhealthy
    string        Detail);
```

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Commands/Health/HealthCommand.cs` | Check all contributors → table |
| `Commands/Metrics/MetricsCommand.cs` | Snapshot / watch / export |
| `Commands/Metrics/MetricsServeCommand.cs` | Inline HTTP server |
| `Services/MetricsCollector.cs` | Gather and expose all counters/gauges |
| `Services/PrometheusExporter.cs` | Render Prometheus text format |
| `Services/HttpMetricsServer.cs` | Thin `HttpListener` server |
| `Health/IHealthContributor.cs` | Interface |
| `Health/StorageHealthContributor.cs` | Storage ping |
| `Health/StreamEngineHealthContributor.cs` | Topic/partition counts |
| `Health/ConsumerGroupHealthContributor.cs` | Total lag |
| `Health/DlqHealthContributor.cs` | DLQ count |
| `Health/SystemHealthContributor.cs` | Memory, disk, CPU |
| `Rendering/HealthTableRenderer.cs` | Spectre table + colour rules |
| `Rendering/MetricsDashboardRenderer.cs` | Live metrics panel |

---

## Deliverables Checklist

- [ ] `Commands/Health/HealthCommand.cs` — `--watch`, `--format json`, `--interval`
- [ ] `Commands/Metrics/MetricsCommand.cs` — `--watch`, `--format prometheus|json|table`
- [ ] `Commands/Metrics/MetricsServeCommand.cs` — `--port`
- [ ] `Services/MetricsCollector.cs`
- [ ] `Services/PrometheusExporter.cs`
- [ ] `Services/HttpMetricsServer.cs` — `HttpListener` only (no ASP.NET)
- [ ] `Health/` — 6 contributor classes
- [ ] `Rendering/HealthTableRenderer.cs`
- [ ] `Rendering/MetricsDashboardRenderer.cs`
- [ ] All commands registered under `health` and `metrics` branches

---

## Acceptance Criteria

1. `beep-stream health` exits 0 when all healthy; exits 1 with at least one warning.
2. `beep-stream health --format json` outputs valid JSON with `status` per component.
3. `beep-stream health` inside Docker container satisfies `HEALTHCHECK`.
4. `beep-stream metrics --format prometheus | grep beep_messages` prints at least 5 metric lines.
5. `beep-stream metrics serve --port 9091` starts; `curl http://localhost:9091/metrics` returns Prometheus text.
6. `beep-stream metrics watch` auto-refreshes every second; Ctrl-C exits with code 0.
7. `beep-stream metrics --format json` is valid JSON with all counters present.
