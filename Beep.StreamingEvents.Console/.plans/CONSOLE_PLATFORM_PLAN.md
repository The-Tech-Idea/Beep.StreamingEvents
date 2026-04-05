# Beep Streaming Console — Phased Implementation Plan

**Target**: A cross-platform interactive CLI + headless daemon that can bootstrap, manage, and operate
a complete Beep Streaming platform (nodes, clusters, topics, producers, consumers, DLQ, sagas,
schemas, tenants) from a single binary with zero external runtime dependencies.

**Platforms**: Windows · Linux · macOS · Docker (Linux container)  
**Runtime**: .NET 10 (net10.0) — single self-contained publish available  
**Entry modes**:
- `beep-stream` — interactive REPL (default, no args)
- `beep-stream <command> [options]` — headless one-shot (CI/DevOps)
- `beep-stream daemon` — long-running node/cluster process (Docker/systemd)

---

## Architecture Overview

```
┌─────────────────────────────────────────────────────────────────┐
│                  Beep.StreamingEvents.Console                   │
│                                                                 │
│  ┌──────────────┐   ┌──────────────┐   ┌──────────────────────┐│
│  │  REPL Shell  │   │ Cmd Dispatch │   │  Daemon Host         ││
│  │ (Spectre.    │   │ (System.     │   │  (IHost + BackgroundS)││
│  │  Console)    │   │  CommandLine)│   │                      ││
│  └──────┬───────┘   └──────┬───────┘   └──────────┬───────────┘│
│         └──────────────────┴──────────────────────┘            │
│                             │                                   │
│                    ┌────────▼────────┐                          │
│                    │  PlatformHost   │  (DI container)          │
│                    │  BeepStreaming  │  ← All 6 providers       │
│                    │  node/cluster   │    registered at startup │
│                    └─────────────────┘                          │
└─────────────────────────────────────────────────────────────────┘
```

### Key NuGet additions (console project only)
| Package | Purpose |
|---|---|
| `Spectre.Console` | Rich terminal UI — tables, trees, progress bars, prompts |
| `Spectre.Console.Cli` | Command-line parsing (composable, testable) |
| `System.CommandLine` | Headless one-shot command parsing (alternate/fallback) |
| `Microsoft.Extensions.Hosting` | `IHost` + DI + `IHostedService` for daemon mode |
| `Microsoft.Extensions.Configuration.Json` | `beep-node.json` config file support |
| `Microsoft.Extensions.Configuration.EnvironmentVariables` | 12-factor env var config |
| `Microsoft.Extensions.Configuration.CommandLine` | CLI override of any config key |

---

## Phase 0 — Project Foundation (Week 1)

**Goal**: Replace the stub `Program.cs` with a compilable multi-mode entry point, wire DI,
and confirm cross-platform build + Docker image generation.

### 0.1 — csproj overhaul
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <AssemblyName>beep-stream</AssemblyName>
    <RootNamespace>TheTechIdea.Beep.StreamandEvents.Console</RootNamespace>
    <DockerDefaultTargetOS>Linux</DockerDefaultTargetOS>
    <!-- Self-contained publish targets -->
    <RuntimeIdentifiers>win-x64;linux-x64;linux-arm64;osx-x64;osx-arm64</RuntimeIdentifiers>
  </PropertyGroup>

  <ItemGroup>
    <!-- Streaming platform -->
    <ProjectReference Include="..\Beep.StreamingEvents\Beep.StreamingEvents.csproj" />
    <ProjectReference Include="..\Beep.StreamingEvents.Sqlite\Beep.StreamingEvents.Sqlite.csproj" />
    <ProjectReference Include="..\Beep.StreamingEvents.LiteDB\Beep.StreamingEvents.LiteDB.csproj" />
    <ProjectReference Include="..\Beep.StreamingEvents.SqlServer\Beep.StreamingEvents.SqlServer.csproj" />
    <ProjectReference Include="..\Beep.StreamingEvents.PostgreSql\Beep.StreamingEvents.PostgreSql.csproj" />
    <ProjectReference Include="..\Beep.StreamingEvents.Redis\Beep.StreamingEvents.Redis.csproj" />
    <!-- Console framework -->
    <PackageReference Include="Spectre.Console" Version="0.*" />
    <PackageReference Include="Spectre.Console.Cli" Version="0.*" />
    <PackageReference Include="Microsoft.Extensions.Hosting" Version="10.*" />
    <PackageReference Include="Microsoft.Extensions.Configuration.Json" Version="10.*" />
    <PackageReference Include="Microsoft.Extensions.Configuration.EnvironmentVariables" Version="10.*" />
    <PackageReference Include="Microsoft.Extensions.Configuration.CommandLine" Version="10.*" />
  </ItemGroup>
</Project>
```

### 0.2 — Entry-point dispatch (`Program.cs`)
```
args == []            → interactive REPL
args[0] == "daemon"  → daemon host (blocking)
args[0] == *          → one-shot command via Spectre.Console.Cli
```

### 0.3 — `PlatformHost` (DI root)
- Reads `beep-node.json` (current dir → `~/.beep/` → `/etc/beep/`)
- Reads `BEEP_*` environment variables (Docker-friendly)
- Selects storage backend via `BEEP_STORAGE_PROVIDER` (default: `inmemory`)
- Registers correct `BeepStreamConfigFile` and calls provider factory registration
- Registers singleton `IBeepStreamNode` or `IBeepStreamCluster`

### 0.4 — Config file schema (`beep-node.json`)
```json
{
  "beep": {
    "nodeId": "node-01",
    "role": "ControllerBroker",
    "storageProvider": "sqlite",
    "storage": {
      "sqlite": { "connectionString": "Data Source=./beep-data/node.db" },
      "postgres": { "connectionString": "Host=db;Database=beep;Username=beep;Password=secret" },
      "sqlserver": { "connectionString": "Server=db;Database=beep;..." },
      "redis": { "connectionString": "redis:6379" },
      "litedb": { "connectionString": "Filename=./beep-data/node.litedb" }
    },
    "cluster": {
      "enabled": false,
      "seeds": [],
      "replicationFactor": 1
    },
    "topics": [],
    "http": { "enabled": false, "port": 9090 }
  }
}
```

### 0.5 — Docker multi-stage update
- Final image: `mcr.microsoft.com/dotnet/runtime:10.0` (already correct)
- Add `BEEP_STORAGE_PROVIDER`, `BEEP_NODE_ID` as documented `ENV` stubs
- Add `HEALTHCHECK` instruction calling `beep-stream health --format json`
- Add `VOLUME /data` mount point
- Document `docker-compose.yml` skeleton (single node, SQLite volume)

### Deliverables Phase 0
- [ ] `Beep.StreamingEvents.Console.csproj` — rewritten
- [ ] `Program.cs` — entry dispatcher (~60 lines)
- [ ] `PlatformHost.cs` — DI builder (~120 lines)
- [ ] `appsettings/beep-node.default.json` — template config
- [ ] `Dockerfile` — updated with HEALTHCHECK + VOLUME
- [ ] `docker-compose.yml` — single-node SQLite starter

---

## Phase 1 — Node Management Commands (Week 2)

**Goal**: Full lifecycle control of a single streaming node from the CLI.

### Command tree: `node`
```
beep-stream node start          Start this node (or start + stay as daemon)
beep-stream node stop           Graceful shutdown
beep-stream node status         Show role, status, uptime, assigned partitions
beep-stream node config show    Print resolved config (masked secrets)
beep-stream node config set <key> <value>  Patch a config key at runtime
beep-stream node reset          Wipe local storage and restart fresh
beep-stream node export         Export node config to stdout (JSON/YAML)
```

### REPL equivalents
All commands above are available in the interactive REPL as short forms:
```
> node start
> node status
> node config show
```

### Output formats
Every command supports `--format [table|json|yaml]` for scripting.

### Implementation files
| File | Responsibility |
|---|---|
| `Commands/Node/NodeStartCommand.cs` | Start `IBeepStreamNode`, optionally stay blocking |
| `Commands/Node/NodeStopCommand.cs` | Graceful `StopAsync` |
| `Commands/Node/NodeStatusCommand.cs` | Rich status table via Spectre |
| `Commands/Node/NodeConfigCommand.cs` | Show/set/export config |
| `Commands/Node/NodeResetCommand.cs` | Wipe storage, restart |

### Daemon mode integration
`beep-stream daemon` calls `Program.CreateHostBuilder(args).Build().RunAsync()` — the
`IHostedService` (`NodeDaemonService.cs`) starts the node and blocks until SIGTERM/Ctrl-C.
Works as a Linux systemd unit, Docker `ENTRYPOINT`, or Windows service.

### Deliverables Phase 1
- [ ] 5 node command classes
- [ ] `Services/NodeDaemonService.cs` — `IHostedService` wrapper
- [ ] `Rendering/NodeStatusRenderer.cs` — Spectre table builder
- [ ] `Commands/Node/` folder wired into root command

---

## Phase 2 — Topic Management (Week 3)

**Goal**: Full CRUD + inspection of topics, partitions, and retention.

### Command tree: `topic`
```
beep-stream topic create <name> [--partitions 4] [--replication 1] [--retention-ms 604800000]
beep-stream topic list           List all topics with partition count and message count
beep-stream topic describe <name>  Partition details, leader, ISR, offset range
beep-stream topic delete <name>  [--confirm]
beep-stream topic alter <name> [--partitions 8] [--retention-ms 0]
beep-stream topic purge <name>   Delete all messages but keep topic definition
beep-stream topic offsets <name> [--group <group>]  Show per-partition committed offsets + lag
beep-stream topic import <file>  Bulk-create topics from JSON/YAML definition file
beep-stream topic export         Dump all topic definitions to stdout
```

### Topic definition file (import/export)
```yaml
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
```

### Deliverables Phase 2
- [ ] `Commands/Topic/` — 8 command classes
- [ ] `Rendering/TopicTableRenderer.cs` — partition/lag/offset tables
- [ ] `Models/TopicDefinitionFile.cs` — import/export POCO + YAML serializer
- [ ] REPL aliases (`t create`, `t list`, etc.)

---

## Phase 3 — Producer & Consumer CLI (Week 4)

**Goal**: Send and receive messages from the terminal — for smoke-testing, load injection, and replay.

### Command tree: `produce`
```
beep-stream produce <topic> <message>               Single message (body = string)
beep-stream produce <topic> --file <path>            Message body from file (binary-safe)
beep-stream produce <topic> --stdin                  Read lines from stdin, one message each
beep-stream produce <topic> --count 1000 --rate 100  Burst/load generator (msgs/sec)
beep-stream produce <topic> --partition <n>          Pin to specific partition
beep-stream produce <topic> --key <partitionKey>     Hash-routed partition
beep-stream produce <topic> --headers "k=v,k2=v2"   Custom headers
beep-stream produce <topic> --idempotent             Wrap with idempotency key
```

### Command tree: `consume`
```
beep-stream consume <topic> [--group <g>]           Stream messages to stdout (live tail)
beep-stream consume <topic> --from-beginning         Reset to offset 0
beep-stream consume <topic> --partition <n>          Single partition
beep-stream consume <topic> --max 50                 Stop after N messages
beep-stream consume <topic> --format [raw|json|hex]  Output format
beep-stream consume <topic> --filter "key=value"     Header-based filter
beep-stream consume <topic> --timeout 10s            Stop if no message in 10 s
```

### Load generator mode
`--count + --rate` uses a `PeriodicTimer` loop, reports progress with a Spectre live progress bar:
```
Producing to [orders.created]  ████████████░░░░░░░░░  600/1000  62 msg/s  Elapsed: 00:00:09
```

### Deliverables Phase 3
- [ ] `Commands/Produce/ProduceCommand.cs` (all flags)
- [ ] `Commands/Consume/ConsumeCommand.cs` (all flags + live tail loop)
- [ ] `Services/LoadGeneratorService.cs`
- [ ] `Rendering/MessageRenderer.cs` — raw / JSON / hex output

---

## Phase 4 — Cluster Management (Week 5)

**Goal**: Bootstrap and manage multi-node clusters. Each extra node is a separate process (or
Docker container) that joins via seed address(es).

### Command tree: `cluster`
```
beep-stream cluster init                  Bootstrap first controller node
beep-stream cluster join --seeds <addr>   Join existing cluster as broker/replica
beep-stream cluster status                Show all nodes, roles, partition maps
beep-stream cluster nodes list            Table: nodeId, role, status, partitionCount, lastSeen
beep-stream cluster nodes add <addr>      Register a new broker node
beep-stream cluster nodes remove <id>     Decommission a node (graceful drain)
beep-stream cluster leader                Show current leader + epoch
beep-stream cluster rebalance             Trigger partition rebalance
beep-stream cluster failover <nodeId>     Manually trigger leader failover for a node
beep-stream cluster topology              ASCII topology diagram
```

### `cluster topology` output (Spectre Tree)
```
Cluster: beep-cluster-01
├── [CONTROLLER] node-01  ●  Partitions: orders(0,1) payments(0)
├── [BROKER]     node-02  ●  Partitions: orders(2,3) payments(1)
└── [REPLICA]    node-03  ○  Syncing... lag=42 msgs
```

### Multi-node Docker Compose
Phase 4 produces a `docker-compose.cluster.yml` template:
```yaml
services:
  node-01:
    image: beep-stream:latest
    environment:
      BEEP_NODE_ID: node-01
      BEEP_ROLE: ControllerBroker
      BEEP_STORAGE_PROVIDER: postgres
      BEEP_STORAGE_POSTGRES_CONNSTR: Host=db;...
    command: daemon
    ports: ["9090:9090"]

  node-02:
    image: beep-stream:latest
    environment:
      BEEP_NODE_ID: node-02
      BEEP_ROLE: Broker
      BEEP_CLUSTER_SEEDS: node-01:9090
    command: daemon

  db:
    image: postgres:17-alpine
    environment:
      POSTGRES_DB: beep
      POSTGRES_USER: beep
      POSTGRES_PASSWORD: secret
    volumes: [pgdata:/var/lib/postgresql/data]

volumes:
  pgdata:
```

### Deliverables Phase 4
- [ ] `Commands/Cluster/` — 10 command classes
- [ ] `Rendering/ClusterTopologyRenderer.cs` — Spectre Tree builder
- [ ] `docker-compose.cluster.yml` template
- [ ] `docker-compose.cluster.redis.yml` template (Redis-backed)
- [ ] `docker-compose.cluster.sqlserver.yml` template

---

## Phase 5 — Consumer Groups & Offset Management (Week 6)

**Goal**: Manage consumer group registrations, offset commits, lag monitoring, and resets.

### Command tree: `group`
```
beep-stream group list                         All consumer groups
beep-stream group describe <group>             Members, topics, per-partition lag table
beep-stream group reset <group> <topic>        Reset offsets
    --to-beginning
    --to-end
    --to-offset <n>
    --to-datetime "2025-01-01T00:00:00Z"
beep-stream group delete <group>
beep-stream group lag <group>                  Live lag monitor (refreshes every N seconds)
beep-stream group lag <group> --watch [--interval 5s]
```

### Live lag dashboard (`group lag --watch`)
Spectre `Live` display updates a table every 5 seconds:
```
Consumer Group: payment-processor          Last refresh: 13:42:05
┌─────────────────────┬───────────┬────────┬───────────┬─────────┐
│ Topic               │ Partition │ HWM    │ Committed │ Lag     │
├─────────────────────┼───────────┼────────┼───────────┼─────────┤
│ orders.created      │     0     │ 10482  │ 10480     │   2     │
│ orders.created      │     1     │  9881  │  9870     │  11  ⚠  │
│ payments.processed  │     0     │  5042  │  5042     │   0  ✓  │
└─────────────────────┴───────────┴────────┴───────────┴─────────┘
```
Lag cells colour-code: ✓ green (0), yellow (1-100), ⚠ red (>100).

### Deliverables Phase 5
- [ ] `Commands/Group/` — 5 command classes
- [ ] `Rendering/LagTableRenderer.cs` — colour-coded live table
- [ ] `Services/LagWatcherService.cs` — polling loop wrapping `IConsumerLagMonitor`

---

## Phase 6 — Dead Letter Queue & Reprocessing (Week 7)

**Goal**: Inspect, replay, and purge the DLQ from the console.

### Command tree: `dlq`
```
beep-stream dlq list [--topic <t>]            All DLQ topics + depth
beep-stream dlq peek <topic> [--max 20]       Show first N messages
beep-stream dlq replay <topic>                Requeue all PendingReplay messages
    [--filter "failureCategory=Transient"]
    [--max 100]
beep-stream dlq purge <topic>                 Delete all messages [--confirm]
beep-stream dlq show <deadLetterId>           Full detail of one record
beep-stream dlq export <topic> <file>         Export to JSON/CSV for analysis
beep-stream dlq watch <topic>                 Live tail of new DLQ arrivals
```

### Deliverables Phase 6
- [ ] `Commands/Dlq/` — 7 command classes
- [ ] `Rendering/DlqTableRenderer.cs`
- [ ] `Services/DlqWatchService.cs` — long-poll via `IDlqReprocessor.PeekAsync`

---

## Phase 7 — Schema Registry (Week 8)

**Goal**: Register, version, validate, and browse event schemas (JSON Schema, Avro definition strings).

### Command tree: `schema`
```
beep-stream schema register <subject> <file>   Register new version from file
    [--format json-schema|avro|protobuf]
beep-stream schema list                          All subjects + latest version
beep-stream schema versions <subject>            All versions for subject
beep-stream schema get <subject> [--version n]  Print schema definition
beep-stream schema check <subject> <file>        Compatibility check vs latest
    [--mode BACKWARD|FORWARD|FULL]
beep-stream schema delete <subject> --version n
beep-stream schema compat <subject> --set FULL   Set compat mode
```

### Deliverables Phase 7
- [ ] `Commands/Schema/` — 7 command classes
- [ ] `Rendering/SchemaRenderer.cs` — syntax-highlighted output via Spectre markup

---

## Phase 8 — Saga & Outbox Inspection (Week 9)

**Goal**: Visibility and control over long-running sagas and transactional outbox.

### Command tree: `saga`
```
beep-stream saga list [--status Running|Failed|TimedOut]
beep-stream saga describe <sagaId>   Full saga state (formatted JSON)
beep-stream saga cancel <sagaId>     Force status → Failed
beep-stream saga retry <sagaId>      Re-trigger from last state
beep-stream saga timed-out           List all timed-out sagas
```

### Command tree: `outbox`
```
beep-stream outbox pending [--max 50]   List pending outbox records
beep-stream outbox dispatch <outboxId>  Manually mark as dispatched
beep-stream outbox abandon              Abandon all stale records [--older-than 24h]
beep-stream outbox stats                Count by status (Pending/Dispatched/Failed/Abandoned)
```

### Deliverables Phase 8
- [ ] `Commands/Saga/` — 5 command classes
- [ ] `Commands/Outbox/` — 4 command classes
- [ ] `Rendering/SagaRenderer.cs`

---

## Phase 9 — Tenant Management (Week 10)

**Goal**: Multi-tenant stream isolation — register, suspend, activate, retire tenants.

### Command tree: `tenant`
```
beep-stream tenant register <tenantId> [--display-name "ACME Corp"] [--partition-strategy hash]
beep-stream tenant list                 All tenants + status
beep-stream tenant describe <tenantId>
beep-stream tenant suspend <tenantId>  [--reason "billing"]
beep-stream tenant activate <tenantId>
beep-stream tenant retire <tenantId>   [--confirm]
beep-stream tenant events <tenantId>   Tail lifecycle events
```

### Deliverables Phase 9
- [ ] `Commands/Tenant/` — 7 command classes
- [ ] `Rendering/TenantTableRenderer.cs`

---

## Phase 10 — Health & Observability (Week 11)

**Goal**: Platform health endpoint, Prometheus metrics export, and diagnostic commands.

### Command tree: `health`
```
beep-stream health                     Overall platform health (node + storage + topics)
beep-stream health --watch             Live refresh every 5 s
beep-stream health --format json       Machine-readable (for Docker HEALTHCHECK)
beep-stream health storage             Storage backend ping + latency
beep-stream health node                Node status, uptime, last heartbeat
beep-stream health cluster             All nodes reachable?
```

### Health output (table)
```
Beep Streaming — Health Report          2026-03-24 13:42:05 UTC
┌─────────────────┬────────────┬──────────────────────────────────┐
│ Component       │ Status     │ Detail                           │
├─────────────────┼────────────┼──────────────────────────────────┤
│ Node            │ ✓ HEALTHY  │ node-01 · Running · 2h 14m uptime│
│ Storage Backend │ ✓ HEALTHY  │ sqlite · 0.4 ms ping             │
│ Topics          │ ✓ HEALTHY  │ 5 topics · 18 partitions         │
│ Consumer Groups │ ⚠ WARN     │ payment-processor lag > 100      │
│ DLQ             │ ✓ HEALTHY  │ 0 pending messages               │
└─────────────────┴────────────┴──────────────────────────────────┘
```

### `metrics` sub-system (optional Prometheus text format)
```
beep-stream metrics              Print Prometheus text metrics to stdout
beep-stream metrics --serve      Start HTTP /metrics endpoint (port 9090)
```
Metrics include: message throughput, consumer lag, DLQ depth, storage latency histogram,
node uptime, topic/partition counts.

### Deliverables Phase 10
- [ ] `Commands/Health/` — health command + watch loop
- [ ] `Commands/Metrics/` — text export + HTTP serve
- [ ] `Services/MetricsCollectorService.cs`
- [ ] `Rendering/HealthTableRenderer.cs`

---

## Phase 11 — Storage Provider Management (Week 12)

**Goal**: Manage storage backend selection, migration, and backup from the CLI.

### Command tree: `storage`
```
beep-stream storage status              Show active provider + connection health
beep-stream storage providers           List all registered providers (from factory)
beep-stream storage switch <provider>   Hot-switch backend (requires node stop)
beep-stream storage migrate <from> <to> Copy all data between backends
beep-stream storage backup <file>       Export snapshots + checkpoints to file
beep-stream storage restore <file>      Import from backup file
beep-stream storage purge               Wipe all storage data [--confirm]
beep-stream storage init                Run DDL for current backend (idempotent)
```

### Storage migration
`migrate` enumerates all topics, reads each partition's messages via `IStorageProvider.ConsumeAsync`,
writes to the target, then migrates checkpoints, snapshots, sagas, schemas, and outbox records.
Renders a live progress panel per storage component.

### Deliverables Phase 11
- [ ] `Commands/Storage/` — 8 command classes
- [ ] `Services/StorageMigrationService.cs` — ordered migration pipeline
- [ ] `Rendering/StorageMigrationRenderer.cs` — live multi-panel progress

---

## Phase 12 — Interactive REPL Mode (Week 13)

**Goal**: A full interactive shell — command history, tab completion, context help, colour-coded output.

### REPL features
| Feature | Implementation |
|---|---|
| Command history | Stored in `~/.beep/.repl_history` (cross-platform path) |
| Tab completion | `Spectre.Console` prompt with registered completions |
| Context prompt | `[node-01 · sqlite]> ` shows active node id + storage |
| Piping | `topic list \| grep orders` — output passes through local grep (via `Process.Start`) |
| Script mode | `beep-stream run <script.beep>` — execute multi-line command files |
| `help` | Full command tree rendered as rich Spectre table |
| `clear` | Console clear |
| `exit` / `quit` | Graceful shutdown |

### Script file format (`.beep`)
```
# Bootstrap a 3-topic platform
topic create orders.created --partitions 4 --retention-ms 604800000
topic create payments.processed --partitions 2
topic create notifications.sent --partitions 1
schema register orders.created ./schemas/OrderCreated.json --format json-schema
tenant register acme --display-name "ACME Corp"
node status
```

### Deliverables Phase 12
- [ ] `Repl/BeepRepl.cs` — main REPL loop
- [ ] `Repl/ReplContext.cs` — active node/provider state
- [ ] `Repl/ReplHistory.cs` — file-backed history manager
- [ ] `Repl/TabCompleter.cs` — completion provider
- [ ] `Repl/ScriptRunner.cs` — `.beep` file interpreter
- [ ] `Commands/RunCommand.cs` — `beep-stream run <file>`

---

## Phase 13 — Platform Bootstrap & Wizard (Week 14)

**Goal**: Zero-config quick-start wizard that asks a few questions and provisions a complete platform.

### `beep-stream init` wizard flow
```
  Beep Streaming — Platform Setup Wizard

  Storage provider? [inmemory / sqlite / litedb / postgres / sqlserver / redis]
  > sqlite

  Database path:  [./beep-data/node.db]
  >

  Node ID:  [node-01]
  >

  Cluster mode?  [y/N]
  > N

  Seed topics? (comma-separated, blank for none)
  > orders.created, payments.processed, notifications.sent

  Default partition count per topic: [2]
  >

  Enable HTTP metrics endpoint?  [y/N]
  > y  Port? [9090]  > 9090

  ──────────────────────────────────────
  Generating  beep-node.json ...  ✓
  Initialising storage backend ...  ✓
  Creating 3 topics ...  ✓
  Starting node node-01 ...  ✓
  ──────────────────────────────────────
  Platform ready.  Type  help  to continue.
```

### Additional bootstrap helpers
```
beep-stream init --preset dev       Dev defaults (inmemory, no cluster)
beep-stream init --preset prod      Production defaults (postgres, cluster-ready)
beep-stream init --from <file>      Provision from a full topology definition YAML
beep-stream init --docker           Output docker-compose.yml instead of starting live
```

### Topology definition YAML (`--from`)
```yaml
node:
  id: node-01
  role: ControllerBroker
  storageProvider: postgres
  storage:
    postgres:
      connectionString: "Host=db;Database=beep;Username=beep;Password=secret"

topics:
  - name: orders.created
    partitions: 4
    retentionMs: 604800000
  - name: payments.processed
    partitions: 2

schemas:
  - subject: orders.created
    file: ./schemas/OrderCreated.json
    format: json-schema

tenants:
  - id: acme
    displayName: ACME Corp
    partitionStrategy: hash
```

### Deliverables Phase 13
- [ ] `Commands/Init/InitCommand.cs` — wizard + `--preset` + `--from` + `--docker`
- [ ] `Services/WizardService.cs` — interactive question flow
- [ ] `Services/TopologyProvisioningService.cs` — idempotent platform provisioner
- [ ] `Models/TopologyDefinitionFile.cs` — YAML-deserializable POCO
- [ ] `templates/docker-compose.dev.yml`
- [ ] `templates/docker-compose.prod.yml`
- [ ] `templates/topology.sample.yaml`

---

## Phase 14 — Packaging & Distribution (Week 15)

**Goal**: Single-file, self-contained binaries for all platforms + Docker Hub image.

### Self-contained publish targets
```powershell
# Windows x64
dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true

# Linux x64
dotnet publish -c Release -r linux-x64 --self-contained true /p:PublishSingleFile=true

# Linux ARM64 (Raspberry Pi / AWS Graviton)
dotnet publish -c Release -r linux-arm64 --self-contained true /p:PublishSingleFile=true

# macOS ARM64 (Apple Silicon)
dotnet publish -c Release -r osx-arm64 --self-contained true /p:PublishSingleFile=true

# macOS x64 (Intel Mac)
dotnet publish -c Release -r osx-x64 --self-contained true /p:PublishSingleFile=true
```

### Docker image targets
```dockerfile
# Multi-platform build
docker buildx build \
  --platform linux/amd64,linux/arm64 \
  -t thetech/beep-stream:latest \
  -t thetech/beep-stream:1.0.0 \
  --push .
```

### CI/CD workflow (GitHub Actions outline)
```yaml
jobs:
  build-and-publish:
    strategy:
      matrix:
        include:
          - os: ubuntu-latest,  rid: linux-x64
          - os: ubuntu-latest,  rid: linux-arm64
          - os: windows-latest, rid: win-x64
          - os: macos-latest,   rid: osx-arm64
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with: { dotnet-version: '10.x' }
      - run: dotnet publish beep-stream.csproj -c Release -r ${{ matrix.rid }} --self-contained true /p:PublishSingleFile=true
      - uses: actions/upload-artifact@v4
        with: { name: beep-stream-${{ matrix.rid }}, path: publish/ }
  
  docker:
    needs: build-and-publish
    runs-on: ubuntu-latest
    steps:
      - uses: docker/build-push-action@v6
        with: { platforms: linux/amd64,linux/arm64, push: true, tags: thetech/beep-stream:latest }
```

### Deliverables Phase 14
- [ ] `publish.ps1` — cross-platform publish script (PowerShell Core, runs on all 3 OSes)
- [ ] `publish.sh` — bash equivalent for Linux/macOS CI
- [ ] `.github/workflows/release.yml` — full CI/CD pipeline
- [ ] `Dockerfile` — finalised multi-platform with `buildx` labels
- [ ] `README.md` update — install instructions for all platforms + Docker

---

## Milestone Summary

| Phase | Name | Status | Key Deliverable |
|---|---|---|---|
| 0 | Foundation | ✅ Complete | Compilable multi-mode entry, DI, config, Docker |
| 1 | Node management | ✅ Complete | `node start/stop/status/config/reset/connect/export` |
| 2 | Topics | ✅ Complete | Full topic CRUD + import/export |
| 3 | Produce & Consume | ✅ Complete | Message send/receive + load gen |
| 4 | Cluster | ✅ Complete | Multi-node bootstrap, docker-compose templates |
| 5 | Consumer Groups | ✅ Complete | Offset mgmt + live lag dashboard |
| 6 | DLQ | ✅ Complete | DLQ inspect/replay/purge/watch/stats |
| 7 | Schema Registry | ✅ Complete | Schema versions + compatibility + import/export |
| 8 | Saga & Outbox | ✅ Complete | Saga/outbox visibility + control |
| 9 | Tenants | ✅ Complete | Multi-tenant registration + streams |
| 10 | Health & Metrics | ✅ Complete | Health table + Prometheus export + capabilities |
| 11 | Storage mgmt | ✅ Complete | Backend switch + migration + backup/restore + verify |
| 12 | REPL | ✅ Complete | Interactive shell + tab-completion + meta-commands |
| 13 | Bootstrap wizard | ✅ Complete | `init` wizard + presets + topology reader |
| 14 | Packaging | ✅ Complete | Dockerfile, docker-compose multi-backend templates |
| 15 | HTML Documentation | ✅ Complete | Full HTML help documentation site |
| **16** | **Connectors** | ⬜ Not started | Source/sink connector lifecycle CLI |
| **17** | **Geo-Replication** | ⬜ Not started | Remote cluster + replication policy commands |
| **18** | **KV / Object Store** | ⬜ Not started | Bucket + key-level CRUD commands |
| **19** | **Rate Limits & Quotas** | ⬜ Not started | Client rate limits, tenant quotas, scheduled messages |
| **20** | **Query / BeepQL** | ⬜ Not started | Interactive query console + continuous queries |
| **21** | **Functions** | ⬜ Not started | Serverless function deploy/start/stop/delete |
| **22** | **Encryption** | ⬜ Not started | Key management + topic encryption config |
| **Total** | | **16/23 Complete** | **Cross-platform streaming CLI + R3 platform domains** |

---

## Phase 16 — Connectors (R3)

**Goal**: Manage source/sink connectors — list, create, pause, resume, restart, delete, and monitor health.

### Command tree: `connector`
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

### Deliverables Phase 16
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

---

## Phase 17 — Geo-Replication (R3)

**Goal**: Register remote clusters, create replication policies, and manage cross-region data replication.

### Command tree: `geo`
```
beep-stream geo cluster list                         All remote clusters
beep-stream geo cluster register [options]            Register a new remote cluster
    --id <clusterId>  --endpoint <url>  --region <name>  --role <Primary|Secondary>  --token <auth>
beep-stream geo cluster remove <clusterId>  [--confirm]

beep-stream geo policy list                           All replication policies
beep-stream geo policy create [options]                Create replication rule
    --name <policyName>  --source <clusterId>  --target <clusterId>
    --mode <Async|Sync|Snapshot>  --conflict <LastWriteWins|SourceWins|TargetWins>
    --topics "t1,t2,..."
beep-stream geo policy delete <policyName>  [--confirm]
beep-stream geo policy status <policyName>            Replication throughput/lag/errors

beep-stream geo pause   <policyName>                  Pause replication
beep-stream geo resume  <policyName>                  Resume replication
beep-stream geo failover <policyName>                 Trigger manual failover
```

### Deliverables Phase 17
- [ ] `Commands/Geo/GeoClusterListCommand.cs`
- [ ] `Commands/Geo/GeoClusterRegisterCommand.cs`
- [ ] `Commands/Geo/GeoClusterRemoveCommand.cs`
- [ ] `Commands/Geo/GeoPolicyListCommand.cs`
- [ ] `Commands/Geo/GeoPolicyCreateCommand.cs`
- [ ] `Commands/Geo/GeoPolicyDeleteCommand.cs`
- [ ] `Commands/Geo/GeoPolicyStatusCommand.cs`
- [ ] `Commands/Geo/GeoPauseCommand.cs`
- [ ] `Commands/Geo/GeoResumeCommand.cs`
- [ ] `Commands/Geo/GeoFailoverCommand.cs`
- [ ] `Rendering/GeoClusterTableRenderer.cs`
- [ ] `Rendering/GeoReplicationStatusRenderer.cs`

---

## Phase 18 — KV / Object Store (R3)

**Goal**: Manage key-value buckets and object buckets, plus key-level get/put/list operations.

### Command tree: `kv` / `object`
```
beep-stream kv bucket list                            All KV buckets
beep-stream kv bucket create <name> [options]         Create a KV bucket
    --history <n>  --ttl <seconds>  --max-size <bytes>  --max-keys <n>
beep-stream kv bucket delete <name>  [--confirm]
beep-stream kv bucket status <name>                   Bucket stats (key count, size, revisions)

beep-stream kv get    <bucket> <key>                  Get value by key
beep-stream kv put    <bucket> <key> <value>          Put value
beep-stream kv keys   <bucket>                        List all keys in bucket

beep-stream object bucket list                        All object buckets
beep-stream object bucket create <name> [options]     Create an object bucket
    --chunk-size <bytes>  --max-object-size <bytes>
beep-stream object bucket delete <name>  [--confirm]
beep-stream object bucket status <name>               Bucket stats (object count, total size)
```

### Deliverables Phase 18
- [ ] `Commands/Kv/KvBucketListCommand.cs`
- [ ] `Commands/Kv/KvBucketCreateCommand.cs`
- [ ] `Commands/Kv/KvBucketDeleteCommand.cs`
- [ ] `Commands/Kv/KvBucketStatusCommand.cs`
- [ ] `Commands/Kv/KvGetCommand.cs`
- [ ] `Commands/Kv/KvPutCommand.cs`
- [ ] `Commands/Kv/KvKeysCommand.cs`
- [ ] `Commands/Object/ObjectBucketListCommand.cs`
- [ ] `Commands/Object/ObjectBucketCreateCommand.cs`
- [ ] `Commands/Object/ObjectBucketDeleteCommand.cs`
- [ ] `Commands/Object/ObjectBucketStatusCommand.cs`
- [ ] `Rendering/KvBucketTableRenderer.cs`
- [ ] `Rendering/ObjectBucketTableRenderer.cs`

---

## Phase 19 — Rate Limits, Quotas & Scheduling (R3)

**Goal**: Configure per-client rate limits, per-tenant quotas, and manage scheduled messages.

### Command tree: `ratelimit` / `quota` / `schedule`
```
beep-stream ratelimit get    <clientId> <topic>       Show rate limit config
beep-stream ratelimit set    <clientId> <topic> [options]  Set rate limit
    --max-mps <n>  --max-bps <n>  --burst <multiplier>
beep-stream ratelimit remove <clientId> <topic>  [--confirm]

beep-stream quota get   <tenantId>                    Show tenant quota
beep-stream quota set   <tenantId> [options]           Set/update quota
    --max-topics <n>  --max-partitions <n>  --max-storage <bytes>
    --max-mps <n>  --max-consumer-groups <n>  --enforcement <Enforce|WarnOnly>
beep-stream quota usage <tenantId>                    Current usage vs quota

beep-stream schedule list  <topic>                    Pending scheduled messages
beep-stream schedule cancel <scheduleId>  [--confirm] Cancel a scheduled delivery
```

### Deliverables Phase 19
- [ ] `Commands/RateLimit/RateLimitGetCommand.cs`
- [ ] `Commands/RateLimit/RateLimitSetCommand.cs`
- [ ] `Commands/RateLimit/RateLimitRemoveCommand.cs`
- [ ] `Commands/Quota/QuotaGetCommand.cs`
- [ ] `Commands/Quota/QuotaSetCommand.cs`
- [ ] `Commands/Quota/QuotaUsageCommand.cs`
- [ ] `Commands/Schedule/ScheduleListCommand.cs`
- [ ] `Commands/Schedule/ScheduleCancelCommand.cs`
- [ ] `Rendering/RateLimitTableRenderer.cs`
- [ ] `Rendering/QuotaUsageRenderer.cs`
- [ ] `Rendering/ScheduleTableRenderer.cs`

---

## Phase 20 — Query / BeepQL Console (R3)

**Goal**: Interactive BeepQL query console — execute ad-hoc queries, explain execution plans, and manage continuous queries.

### Command tree: `query`
```
beep-stream query <ql-expression>                     Execute a one-shot BeepQL query
beep-stream query --explain <ql-expression>           Show execution plan
beep-stream query --interactive                       Open interactive query REPL
beep-stream query continuous list                     All continuous queries
beep-stream query continuous drop <name>  [--confirm] Remove continuous query
```

### Interactive query REPL
```
beepql> SELECT * FROM orders.created WHERE amount > 100 LIMIT 10
┌──────────────┬─────────────────────────────────────────────┬───────────┐
│ Partition    │ Key                                         │ Value     │
├──────────────┼─────────────────────────────────────────────┼───────────┤
│ 0            │ order-123                                   │ {…}       │
│ 2            │ order-456                                   │ {…}       │
└──────────────┴─────────────────────────────────────────────┴───────────┘
(2 rows · 14 ms)

beepql> EXPLAIN SELECT * FROM orders.created WHERE amount > 100
Step 1  TopicScan(orders.created)         EstCost: 0.80
Step 2  Filter(amount > 100)              EstCost: 0.10
Step 3  Projection(*)                     EstCost: 0.01
```

### Deliverables Phase 20
- [ ] `Commands/Query/QueryExecuteCommand.cs`
- [ ] `Commands/Query/QueryExplainCommand.cs`
- [ ] `Commands/Query/QueryInteractiveCommand.cs`
- [ ] `Commands/Query/ContinuousQueryListCommand.cs`
- [ ] `Commands/Query/ContinuousQueryDropCommand.cs`
- [ ] `Rendering/QueryResultRenderer.cs`
- [ ] `Rendering/ExecutionPlanRenderer.cs`

---

## Phase 21 — Functions (R3)

**Goal**: Deploy, manage, and monitor serverless stream-processing functions (map, filter, aggregate, join).

### Command tree: `function`
```
beep-stream function list                             All deployed functions + status
beep-stream function status <name>                    Detailed function info + metrics
beep-stream function deploy <name> [options]          Deploy a new function
    --input <topic>  --output <topic>  --dead-letter <topic>
    --type <Map|Filter|Aggregate|Join|Custom>
    --parallelism <n>  --class <className>  --expression <expr>
    --key-expr <expr>  --aggregate-expr <expr>
    --window-type <Tumbling|Sliding|Session>  --window-size <duration>
    --join-topic <topic>  --join-type <Inner|Left|Right>
    --max-retries <n>  --props "k=v,..."
beep-stream function start   <name>                   Start a stopped function
beep-stream function stop    <name>                   Stop a running function
beep-stream function pause   <name>                   Pause processing
beep-stream function resume  <name>                   Resume processing
beep-stream function delete  <name>  [--confirm]      Remove function
```

### Deliverables Phase 21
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

---

## Phase 22 — Encryption (R3)

**Goal**: Manage encryption keys and configure per-topic encryption at rest.

### Command tree: `encryption`
```
beep-stream encryption key list                       All encryption key IDs
beep-stream encryption key generate <keyId>            Generate a new encryption key
beep-stream encryption key rotate   <keyId>            Rotate an existing key
beep-stream encryption key delete   <keyId>  [--confirm]

beep-stream encryption topic get <topicName>          Show topic encryption config
beep-stream encryption topic set <topicName> [options] Configure topic encryption
    --enabled <true|false>  --key-id <keyId>  --algorithm <AES-256-GCM>
```

### Deliverables Phase 22
- [ ] `Commands/Encryption/EncryptionKeyListCommand.cs`
- [ ] `Commands/Encryption/EncryptionKeyGenerateCommand.cs`
- [ ] `Commands/Encryption/EncryptionKeyRotateCommand.cs`
- [ ] `Commands/Encryption/EncryptionKeyDeleteCommand.cs`
- [ ] `Commands/Encryption/EncryptionTopicGetCommand.cs`
- [ ] `Commands/Encryption/EncryptionTopicSetCommand.cs`
- [ ] `Rendering/EncryptionKeyTableRenderer.cs`
- [ ] `Rendering/EncryptionConfigRenderer.cs`

---

## Cross-Platform Notes

### File paths
Always use `Path.Combine`, never hardcoded `/` or `\` separators.  
Config search order uses `Environment.SpecialFolder.UserProfile` and `Environment.SpecialFolder.ApplicationData`.

### Terminal detection
Respect `NO_COLOR` env var (disable Spectre colour when set).  
Detect non-interactive TTY (`Console.IsInputRedirected`) — suppress spinners/progress in pipes.

### Signals
Handle `SIGTERM` (Linux/macOS) and `Ctrl+C` (all platforms) via `CancellationToken` from `IHostApplicationLifetime`.  
On Windows, additionally hook `SetConsoleCtrlHandler` for graceful shutdown.

### Docker-specific
- All configuration must be fully overridable via `BEEP_*` environment variables.
- `HEALTHCHECK` calls `beep-stream health --format json`; exits 0 = healthy, 1 = degraded, 2 = unhealthy.
- Storage paths default to `/data` inside a Docker `VOLUME`.
- No `EXPOSE` required for daemon mode; add `EXPOSE 9090` only if metrics HTTP is enabled.

---

## File Structure (target, post all phases)

```
Beep.StreamingEvents.Console/
├── Program.cs                         Entry dispatcher
├── PlatformHost.cs                    DI builder / config loader
├── Beep.StreamingEvents.Console.csproj
├── Dockerfile
├── docker-compose.yml
├── docker-compose.cluster.yml
├── docker-compose.cluster.redis.yml
├── docker-compose.cluster.sqlserver.yml
├── publish.ps1
├── publish.sh
├── appsettings/
│   ├── beep-node.default.json
│   └── beep-node.production.json
├── templates/
│   ├── topology.sample.yaml
│   ├── docker-compose.dev.yml
│   └── docker-compose.prod.yml
├── Commands/
│   ├── Node/          NodeStart · NodeStop · NodeStatus · NodeConfig · NodeReset
│   ├── Topic/         TopicCreate · TopicList · TopicDescribe · TopicDelete ·
│   │                  TopicAlter · TopicPurge · TopicOffsets · TopicImport · TopicExport
│   ├── Produce/       ProduceCommand
│   ├── Consume/       ConsumeCommand
│   ├── Cluster/       ClusterInit · ClusterJoin · ClusterStatus · ClusterNodes ·
│   │                  ClusterLeader · ClusterRebalance · ClusterFailover · ClusterTopology
│   ├── Group/         GroupList · GroupDescribe · GroupReset · GroupDelete · GroupLag
│   ├── Dlq/           DlqList · DlqPeek · DlqReplay · DlqPurge · DlqShow · DlqExport · DlqWatch
│   ├── Schema/        SchemaRegister · SchemaList · SchemaVersions · SchemaGet ·
│   │                  SchemaCheck · SchemaDelete · SchemaCompat
│   ├── Saga/          SagaList · SagaDescribe · SagaCancel · SagaRetry · SagaTimedOut
│   ├── Outbox/        OutboxPending · OutboxDispatch · OutboxAbandon · OutboxStats
│   ├── Tenant/        TenantRegister · TenantList · TenantDescribe · TenantSuspend ·
│   │                  TenantActivate · TenantRetire · TenantEvents
│   ├── Health/        HealthCommand
│   ├── Metrics/       MetricsCommand
│   ├── Storage/       StorageStatus · StorageProviders · StorageSwitch · StorageMigrate ·
│   │                  StorageBackup · StorageRestore · StoragePurge · StorageInit
│   ├── Connector/     ConnectorList · ConnectorStatus · ConnectorCreate · ConnectorDelete ·
│   │                  ConnectorPause · ConnectorResume · ConnectorRestart · ConnectorTypes ·
│   │                  ConnectorHealth
│   ├── Geo/           GeoClusterList · GeoClusterRegister · GeoClusterRemove ·
│   │                  GeoPolicyList · GeoPolicyCreate · GeoPolicyDelete · GeoPolicyStatus ·
│   │                  GeoPause · GeoResume · GeoFailover
│   ├── Kv/            KvBucketList · KvBucketCreate · KvBucketDelete · KvBucketStatus ·
│   │                  KvGet · KvPut · KvKeys
│   ├── Object/        ObjectBucketList · ObjectBucketCreate · ObjectBucketDelete ·
│   │                  ObjectBucketStatus
│   ├── RateLimit/     RateLimitGet · RateLimitSet · RateLimitRemove
│   ├── Quota/         QuotaGet · QuotaSet · QuotaUsage
│   ├── Schedule/      ScheduleList · ScheduleCancel
│   ├── Query/         QueryExecute · QueryExplain · QueryInteractive ·
│   │                  ContinuousQueryList · ContinuousQueryDrop
│   ├── Function/      FunctionList · FunctionStatus · FunctionDeploy · FunctionStart ·
│   │                  FunctionStop · FunctionPause · FunctionResume · FunctionDelete
│   ├── Encryption/    EncryptionKeyList · EncryptionKeyGenerate · EncryptionKeyRotate ·
│   │                  EncryptionKeyDelete · EncryptionTopicGet · EncryptionTopicSet
│   ├── Init/          InitCommand
│   └── RunCommand.cs
├── Repl/
│   ├── BeepRepl.cs
│   ├── ReplContext.cs
│   ├── ReplHistory.cs
│   ├── TabCompleter.cs
│   └── ScriptRunner.cs
├── Rendering/
│   ├── NodeStatusRenderer.cs
│   ├── TopicTableRenderer.cs
│   ├── MessageRenderer.cs
│   ├── ClusterTopologyRenderer.cs
│   ├── LagTableRenderer.cs
│   ├── DlqTableRenderer.cs
│   ├── SchemaRenderer.cs
│   ├── SagaRenderer.cs
│   ├── TenantTableRenderer.cs
│   ├── HealthTableRenderer.cs
│   ├── StorageMigrationRenderer.cs
│   ├── ConnectorTableRenderer.cs
│   ├── ConnectorHealthRenderer.cs
│   ├── GeoClusterTableRenderer.cs
│   ├── GeoReplicationStatusRenderer.cs
│   ├── KvBucketTableRenderer.cs
│   ├── ObjectBucketTableRenderer.cs
│   ├── RateLimitTableRenderer.cs
│   ├── QuotaUsageRenderer.cs
│   ├── ScheduleTableRenderer.cs
│   ├── QueryResultRenderer.cs
│   ├── ExecutionPlanRenderer.cs
│   ├── FunctionTableRenderer.cs
│   ├── FunctionDetailRenderer.cs
│   ├── EncryptionKeyTableRenderer.cs
│   └── EncryptionConfigRenderer.cs
├── Services/
│   ├── NodeDaemonService.cs
│   ├── LoadGeneratorService.cs
│   ├── LagWatcherService.cs
│   ├── DlqWatchService.cs
│   ├── MetricsCollectorService.cs
│   ├── StorageMigrationService.cs
│   ├── WizardService.cs
│   └── TopologyProvisioningService.cs
└── Models/
    ├── TopicDefinitionFile.cs
    ├── TopologyDefinitionFile.cs
    └── OutputFormat.cs
```
