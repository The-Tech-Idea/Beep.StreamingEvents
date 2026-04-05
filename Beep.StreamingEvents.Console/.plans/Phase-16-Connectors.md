# Phase 16 — Connectors (R3)

**Goal**: Manage source/sink connectors — list, create, pause, resume, restart, delete,
and monitor connector health from the CLI.

**Estimated effort**: 3 days
**Prerequisite**: Phase 0 (DI), Phase 2 (topics). `IStreamingAdminService` Connector methods
must be available in the engine.

---

## R3 Service Methods Used

From `IStreamingAdminService`:
```csharp
ListConnectorsAsync()                            → IReadOnlyList<ConnectorSummaryDto>
GetConnectorStatusAsync(string connectorName)    → ConnectorDetailDto
CreateConnectorAsync(CreateConnectorViewModel)   → ConnectorSummaryDto
DeleteConnectorAsync(string connectorName)       → bool
PauseConnectorAsync(string connectorName)        → bool
ResumeConnectorAsync(string connectorName)       → bool
RestartConnectorAsync(string connectorName)      → bool
GetConnectorTypesAsync()                         → IReadOnlyList<ConnectorTypeDto>
GetConnectorHealthAsync()                        → ConnectorHealthDto
```

---

## Command Tree

```
beep-stream connector list                           All connectors + status summary
beep-stream connector status <name>                  Detailed connector info + metrics
beep-stream connector create <name> [options]        Deploy a new connector
    --class <className>   --topic <topic>  --tasks <n>  --props "k=v,..."
beep-stream connector delete <name>  [--confirm]     Remove connector
beep-stream connector pause  <name>                  Pause connector tasks
beep-stream connector resume <name>                  Resume paused connector
beep-stream connector restart <name>                 Restart connector tasks
beep-stream connector types                          List available connector types
beep-stream connector health                         Health overview of all connectors
```

REPL aliases: `connector list`, `connector status <name>`, etc.

---

## Command Details

### `connector list`

```
Connectors (4)
┌────────────────────┬──────────┬──────────┬──────────────────┬────────┬──────────┬──────────┐
│ Name               │ Type     │ Direction│ Topic            │ Status │ Tasks    │ Records  │
├────────────────────┼──────────┼──────────┼──────────────────┼────────┼──────────┼──────────┤
│ pg-source-orders   │ postgres │ Source   │ orders.created   │ ✓ Running │ 2     │ 15,420   │
│ s3-sink-archive    │ s3       │ Sink     │ audit.events     │ ✓ Running │ 1     │ 8,102    │
│ http-webhook       │ http     │ Sink     │ notifications    │ ⚠ Failed  │ 1     │ 3,200    │
│ kafka-bridge       │ kafka    │ Source   │ external.feed    │ ‖ Paused  │ 3     │ 0        │
└────────────────────┴──────────┴──────────┴──────────────────┴────────┴──────────┴──────────┘
```

### `connector status <name>`

Extended panel with configuration details, error messages, and per-task metrics.

### `connector create`

Accepts `--class`, `--topic`, `--tasks`, and arbitrary `--props` key-value pairs.
Calls `CreateConnectorAsync(CreateConnectorViewModel)`.

### `connector health`

Aggregate health dashboard:
```
Connector Health
  Total: 4   Running: 2   Failed: 1   Paused: 1

  ⚠ http-webhook  — 3 consecutive errors — last: "Connection refused"
```

---

## Deliverables

- [ ] `Commands/Connector/ConnectorListCommand.cs`
- [ ] `Commands/Connector/ConnectorStatusCommand.cs`
- [ ] `Commands/Connector/ConnectorCreateCommand.cs`
- [ ] `Commands/Connector/ConnectorDeleteCommand.cs`
- [ ] `Commands/Connector/ConnectorPauseCommand.cs`
- [ ] `Commands/Connector/ConnectorResumeCommand.cs`
- [ ] `Commands/Connector/ConnectorRestartCommand.cs`
- [ ] `Commands/Connector/ConnectorTypesCommand.cs`
- [ ] `Commands/Connector/ConnectorHealthCommand.cs`
- [ ] `Rendering/ConnectorTableRenderer.cs`
- [ ] `Rendering/ConnectorHealthRenderer.cs`
- [ ] Register `connector` branch in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`
