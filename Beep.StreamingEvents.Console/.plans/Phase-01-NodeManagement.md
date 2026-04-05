# Phase 1 — Node Management Commands

**Goal**: Full lifecycle control of a single streaming node from both the CLI and the interactive REPL.

**Estimated effort**: 3 days  
**Prerequisite**: Phase 0 complete — `PlatformHost`, DI, and entry dispatcher working.

---

## Command Tree

```
beep-stream node start          Start the node (optionally stay blocking if not daemon)
beep-stream node stop           Graceful shutdown of a running node
beep-stream node status         Print role, status, uptime, provider, assigned partitions
beep-stream node config show    Print fully-resolved config (masked secrets)
beep-stream node config set <key> <value>   Patch one config key at runtime
beep-stream node reset          Wipe local storage and re-initialise fresh
beep-stream node export         Dump node config to stdout (JSON or YAML)
```

REPL short forms (available inside interactive shell):
```
> node start
> node stop
> node status
> node config show
> node config set storageProvider sqlite
> node reset
> node export
```

---

## Global Flag

Every command supports:
```
--format [table|json|yaml]    Output format (default: table)
--quiet                       Suppress decorative output — errors only (useful in scripts)
```

---

## Implementation Files

### `Commands/Node/NodeStartCommand.cs`
- Resolves `IBeepStreamNode` from DI.
- Calls `node.StartAsync(ct)`.
- If `--blocking` flag is set (or mode is REPL), waits for Ctrl-C via `CancellationToken`.
- Prints start confirmation with Spectre panel.

```
┌──────────────────────────────────────┐
│   Beep Streaming Node Started        │
│   ID       :  node-01                │
│   Role     :  ControllerBroker       │
│   Storage  :  sqlite                 │
│   Started  :  2026-03-24 13:42:00    │
└──────────────────────────────────────┘
```

### `Commands/Node/NodeStopCommand.cs`
- Calls `node.StopAsync(ct)` with a 30-second timeout.
- Displays a countdown spinner while draining.
- Exits with code 0 on clean stop, 1 on timeout.

### `Commands/Node/NodeStatusCommand.cs`
- Reads `node.NodeId`, `node.Status`, `node.Role`, `node.AssignedPartitions`.
- Queries `IStorageProvider.ListTopicsAsync` for topic count.
- Renders a Spectre table:

```
Node Status — node-01
┌─────────────────────┬────────────────────────────────┐
│ Property            │ Value                          │
├─────────────────────┼────────────────────────────────┤
│ Node ID             │ node-01                        │
│ Status              │ ✓ Running                      │
│ Role                │ ControllerBroker               │
│ Storage Provider    │ sqlite                         │
│ Uptime              │ 2h 14m 33s                     │
│ Topics              │ 5                              │
│ Assigned Partitions │ orders(0,1) payments(0)        │
│ Started At          │ 2026-03-24 11:27:00 UTC        │
└─────────────────────┴────────────────────────────────┘
```

### `Commands/Node/NodeConfigCommand.cs`
Two sub-commands: `show` and `set`.

**`show`**:
- Reads the fully resolved `IConfiguration`.
- Masks values whose key contains `password`, `secret`, `connstr`, `connectionstring`.
- Renders as a key-value table (or JSON/YAML with `--format`).

**`set <key> <value>`**:
- Validates the key exists in the default config schema.
- Writes the patch to the user-level config file (`~/.beep/beep-node.json`).
- Prints confirmation of the written value.
- Notes that some changes require a node restart.

### `Commands/Node/NodeResetCommand.cs`
- Requires `--confirm` flag (or prompts interactively).
- Calls `node.StopAsync`.
- Deletes all storage artefacts for the current backend (drops tables / deletes DB file).
- Re-creates schema via `StorageInit`.
- Restarts the node.

### `Commands/Node/NodeExportCommand.cs`
- Serialises the resolved config to JSON (default) or YAML (`--format yaml`).
- Masks secrets unless `--reveal-secrets` is explicitly set.
- Writes to stdout (pipe-safe) or `--output <file>`.

---

## `Services/NodeDaemonService.cs`

`IHostedService` implementation:

```csharp
public sealed class NodeDaemonService : IHostedService
{
    private readonly IBeepStreamNode _node;
    private readonly ILogger<NodeDaemonService> _logger;

    public NodeDaemonService(IBeepStreamNode node, ILogger<NodeDaemonService> logger)
        => (_node, _logger) = (node, logger);

    public async Task StartAsync(CancellationToken ct)
    {
        _logger.LogInformation("Starting node {NodeId}...", _node.NodeId);
        await _node.StartAsync(ct);
        _logger.LogInformation("Node {NodeId} running as {Role}", _node.NodeId, _node.Role);
    }

    public async Task StopAsync(CancellationToken ct)
    {
        _logger.LogInformation("Stopping node {NodeId}...", _node.NodeId);
        await _node.StopAsync(ct);
    }
}
```

---

## `Rendering/NodeStatusRenderer.cs`

Encapsulates all Spectre table-building for node status, config table, and start/stop panels.

```csharp
public static class NodeStatusRenderer
{
    public static Table BuildStatusTable(IBeepStreamNode node, int topicCount) { ... }
    public static Table BuildConfigTable(IConfiguration config) { ... }
    public static Panel BuildStartPanel(IBeepStreamNode node) { ... }
}
```

---

## Daemon Mode Integration

```
beep-stream daemon
```

Calls `PlatformHost.Build(args).RunAsync()` — the `NodeDaemonService` starts the node and
blocks until `SIGTERM` (Linux/macOS), `Ctrl-C`, or Windows service stop signal.

**systemd unit file template** (saved to `templates/beep-stream.service`):
```ini
[Unit]
Description=Beep Streaming Node
After=network.target

[Service]
Type=simple
WorkingDirectory=/opt/beep
ExecStart=/usr/local/bin/beep-stream daemon
EnvironmentFile=/etc/beep/beep-node.env
Restart=on-failure
RestartSec=5s

[Install]
WantedBy=multi-user.target
```

---

## Deliverables Checklist

- [ ] `Commands/Node/NodeStartCommand.cs`
- [ ] `Commands/Node/NodeStopCommand.cs`
- [ ] `Commands/Node/NodeStatusCommand.cs`
- [ ] `Commands/Node/NodeConfigCommand.cs` (show + set sub-commands)
- [ ] `Commands/Node/NodeResetCommand.cs`
- [ ] `Commands/Node/NodeExportCommand.cs`
- [ ] `Services/NodeDaemonService.cs`
- [ ] `Rendering/NodeStatusRenderer.cs`
- [ ] `templates/beep-stream.service` — systemd unit template
- [ ] All 6 commands registered in the root `CommandApp`

---

## Acceptance Criteria

1. `beep-stream node start` exits 0 and prints the start panel.
2. `beep-stream node status --format json` prints valid JSON to stdout with no decoration.
3. `beep-stream node config show` masks connection strings correctly.
4. `beep-stream node config set nodeId new-id` writes to `~/.beep/beep-node.json`.
5. `beep-stream node reset --confirm` wipes and re-creates storage without errors.
6. `beep-stream daemon` blocks and exits cleanly on Ctrl-C with exit code 0.
7. Docker: `docker run beep-stream daemon` starts and the `HEALTHCHECK` passes.
