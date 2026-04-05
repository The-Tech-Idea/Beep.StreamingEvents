# Phase 13 — Bootstrap Wizard

**Goal**: An interactive `init` wizard that guides first-time users through full platform
configuration in under 5 minutes. Supports presets, YAML/JSON topology file input, and
Docker Compose generation.

**Estimated effort**: 3 days  
**Prerequisite**: Phase 0 (config schema) + Phase 11 (storage init). The wizard generates
valid `beep-node.json` files and optionally runs `storage init`.

---

## Command Tree

```
beep-stream init                    Interactive guided wizard
beep-stream init --preset dev       Pre-fill defaults for local development
beep-stream init --preset prod      Pre-fill defaults for production Kubernetes
beep-stream init --from topology.yaml  Import topology instead of wizard questions
beep-stream init --docker           Also generate docker-compose.yml
beep-stream init --dry-run          Show what would be written without writing
```

---

## Wizard Flow (interactive mode)

Rendered with Spectre `AnsiConsole.Ask<T>` and `SelectionPrompt<T>`.

### Step 1 — Welcome Screen

```
╔══════════════════════════════════════════════════════════════════╗
║           Beep Streaming Platform — Quick Setup Wizard           ║
╚══════════════════════════════════════════════════════════════════╝

This wizard will guide you through configuring your streaming node.
It will create: beep-node.json  (and optionally docker-compose.yml)

Press Enter to begin or Ctrl-C to abort.
```

### Step 2 — Node Identity

```
? Node ID                    [node-01]  › 
? Display Name               [My Beep Node]  › 
? Node Role                  ❯ ControllerBroker
                               Broker
                               Replica
```

### Step 3 — Storage Provider

```
? Storage provider           ❯ sqlite   (local file — great for dev)
                               litedb   (embedded document store)
                               postgres (production-grade relational)
                               sqlserver(Microsoft SQL Server)
                               redis    (in-memory, fast)
                               inmemory (no persistence, testing only)

[sqlite selected]
? SQLite file path           [./beep-data/node.db]  › 
```

Sub-prompts vary by provider:

| Provider | Additional prompts |
|---|---|
| `sqlite` | File path |
| `litedb` | File path |
| `postgres` | Host, port (5432), database, username, password |
| `sqlserver` | Server, database, integrated security Y/N, or user+password |
| `redis` | Connection string (e.g. `localhost:6379,password=secret`) |

Connection is tested immediately after entry. If it fails, user is prompted to retry or skip.

### Step 4 — Topics

```
? Create initial topics?     [Y/n]  › Y

Add topics (empty name to finish):
  Topic name    › orders.created
  Partitions    [1] › 4
  Retention     [7 days] › 

  Topic name    › payments.processed
  Partitions    [1] › 2
  Retention     [7 days] › 

  Topic name    › (Enter)  ← done
```

### Step 5 — Cluster

```
? Enable cluster mode?       [y/N]  › N
```

If yes:
```
? Seed node addresses        (comma-separated, e.g. node-02:9090,node-03:9090)
  › 
? Replication factor         [1]  › 2
```

### Step 6 — HTTP / Observability

```
? Enable HTTP metrics server?  [y/N]  › Y
? Port                         [9090]  › 
? Expose /health endpoint?     [Y/n]  › Y
```

### Step 7 — Docker Compose

```
? Generate docker-compose.yml?  [y/N]  › Y
? Output path                   [./docker-compose.yml]  › 
```

### Step 8 — Review + Write

Shows a YAML preview of the resulting `beep-node.json` (secrets masked):

```
beep-node.json
─────────────────────────────────────────────────────────
nodeId      : node-01
role        : ControllerBroker
storageProvider: sqlite
storage.sqlite.connectionString: ./beep-data/node.db
topics      : orders.created (4p), payments.processed (2p)
cluster     : disabled
http        : enabled, port 9090
─────────────────────────────────────────────────────────

? Write these files?  [Y/n]  › Y
```

Output:
```
✓ beep-node.json written
✓ docker-compose.yml written
✓ Storage schema initialised (sqlite)

Next steps:
  • beep-stream daemon                    Start the node
  • beep-stream node status               Verify it's running
  • beep-stream topic list                See your topics
  • docker compose up                    Or run via Docker
```

---

## Presets

### `--preset dev`

Pre-fills without asking interactive questions:

| Setting | Value |
|---|---|
| Node ID | `dev-node-01` |
| Role | `ControllerBroker` |
| Storage | `sqlite`, `./beep-data/dev.db` |
| Topics | `events.in` (1p), `events.out` (1p), `dead.letters` (1p) |
| Cluster | disabled |
| HTTP | enabled, port 9090 |

Still prompts for confirmation before writing.

### `--preset prod`

| Setting | Value |
|---|---|
| Node ID | Prompted (no default) |
| Role | Prompted |
| Storage | `postgres` (prompted for credentials) |
| Topics | None (add separately) |
| Cluster | Prompts for seeds |
| HTTP | enabled, port 9090 |
| Init storage | No — only prints the `storage init` command |

---

## Topology File Import (`--from topology.yaml`)

Skips interactive questions; reads all settings from a YAML file:

```yaml
# topology.yaml
node:
  id: node-01
  role: ControllerBroker

storage:
  provider: postgres
  connectionString: "Host=db;Database=beep;Username=beep;Password=secret"

topics:
  - name: orders.created
    partitions: 4
  - name: payments.processed
    partitions: 2

cluster:
  enabled: true
  seeds: ["node-02:9090", "node-03:9090"]
  replicationFactor: 2

http:
  enabled: true
  port: 9090
```

Runs validation (connection test + schema check) and writes `beep-node.json` + optional compose.

---

## Docker Compose Generation

`--docker` writes a `docker-compose.yml` tailored to the chosen storage backend:

```
beep-stream init --preset dev --docker --dry-run

[✓] Would write ./beep-node.json  (36 lines)
[✓] Would write ./docker-compose.yml  (28 lines)
[○] Storage init: not run (--dry-run)
```

The compose template maps:
- `BEEP_*` env vars from the generated config.
- A `volumes:` block for persistent storage (except `inmemory` / `redis`).
- A `depends_on:` for any companion service (postgres, redis, sqlserver).

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Commands/Init/InitCommand.cs` | Entry command, dispatch to wizard or file |
| `Wizard/WizardRunner.cs` | Step-by-step interactive prompts |
| `Wizard/WizardState.cs` | Accumulator for all collected answers |
| `Wizard/WizardPresets.cs` | `dev` / `prod` preset definitions |
| `Wizard/TopologyFileReader.cs` | YAML topology → `WizardState` |
| `Wizard/NodeConfigWriter.cs` | `WizardState` → `beep-node.json` |
| `Wizard/DockerComposeWriter.cs` | `WizardState` → `docker-compose.yml` |
| `Wizard/ConnectionTester.cs` | Quick connectivity test per provider |

---

## Deliverables Checklist

- [ ] `Commands/Init/InitCommand.cs` — all flags wired
- [ ] `Wizard/WizardRunner.cs` — 8-step interactive flow
- [ ] `Wizard/WizardState.cs`
- [ ] `Wizard/WizardPresets.cs` — dev + prod
- [ ] `Wizard/TopologyFileReader.cs` — YAML parse → state
- [ ] `Wizard/NodeConfigWriter.cs` — write `beep-node.json`
- [ ] `Wizard/DockerComposeWriter.cs` — write compose file
- [ ] `Wizard/ConnectionTester.cs` — per-provider ping
- [ ] `init` command registered in `CommandApp`

---

## Acceptance Criteria

1. `beep-stream init --preset dev --dry-run` prints file previews without writing anything.
2. `beep-stream init --preset dev` writes `beep-node.json` and runs `storage init` on SQLite.
3. `beep-stream init --from topology.yaml --docker` writes both config and compose files.
4. If postgres connection fails during wizard, user is prompted to retry or skip.
5. `beep-stream init` (interactive) completes in under 10 prompts for a dev setup.
6. Generated `beep-node.json` is valid per the Phase 0 config schema.
7. Generated `docker-compose.yml` is valid YAML and passes `docker compose config`.
