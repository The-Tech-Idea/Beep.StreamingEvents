# Phase 15 — Full HTML Help Documentation

## Goal

Create a complete, professional, browser-ready HTML documentation site for the Beep Streaming
Platform in the `Help\` folder.  
Style and tooling must match the existing BeepDM docs (`DataManagementEngineStandard/Docs/`) 
exactly: same CSS variables, same `NavigationManager` pattern, same Prism.js syntax
highlighting, same dark/light theme toggle, same collapsible sidebar.

No web server required — all pages work when opened directly from the filesystem.

---

## Prerequisites

- Phases 0–14 fully implemented (the docs reference live features and real command names)
- `Help\` folder exists at `c:\...\Beep.StreamingEvents\Help\`

---

## Effort Estimate

**5 days** (1 day shared assets + 3 days content pages + 1 day review/polish)

---

## Reference Baseline (BeepDM)

| Asset | Location | Notes |
|---|---|---|
| `sphinx-style.css` | `BeepDM\DataManagementEngineStandard\Docs\` | CSS custom properties — brand `#2962ff`, dark theme via `[data-theme="dark"]` |
| `navigation.js` | same folder | `NavigationManager` class, embedded HTML sidebar, theme toggle, search |
| `_template.html` | same folder | Breadcrumb nav, `page-header`, `section.section`, `nav-links`, `documentation-footer` |
| `index.html` | same folder | Feature-grid cards, quick-start buttons |

### Tech Stack (identical to BeepDM)

- CSS: own `sphinx-style.css` (adapted — brand color changed to `#00897b` teal streaming theme)
- Icons: Bootstrap Icons 1.10.5 (`cdn.jsdelivr.net`)
- Syntax highlight: Prism.js (`prism-tomorrow.min.css` + autoloader, from `cdnjs`)
- Font: Inter 400/500/600/700 (Google Fonts)
- JS: own `navigation.js` (adapted `NavigationManager` with streaming-platform page map)
- Theme: `toggleTheme()` in `navigation.js`, persisted in `localStorage`
- Mobile: `toggleSidebar()` in `navigation.js`

---

## Deliverables — Shared Assets (3 files)

### `Help\sphinx-style.css`

Adapt from BeepDM version. Change only:

| Variable | BeepDM value | Streaming value |
|---|---|---|
| `--color-brand-primary` | `#2962ff` (blue) | `#00897b` (teal) |
| `--color-brand-secondary` | `#0039cb` | `#00695c` |
| `--color-brand-light` | `#e3f2fd` | `#e0f2f1` |

Everything else (layout, typography, dark-theme variables, `.section`, `.nav-links`,
`.breadcrumb-nav`, `.feature-grid`, `.page-header`, table styles, code-block styles) stays
identical to the reference.

### `Help\navigation.js`

Adapt from BeepDM version. Replace `getNavigationHTML()` inner HTML with the streaming
platform sidebar structure:

```
Logo block: "Beep Streaming" / version badge
Search input (.search-input)
<ul class="nav-menu">
  Home (index.html)
  🚀 Getting Started   [collapsible section id="nav-getting-started"]
      Getting Started     → getting-started.html
      Bootstrap Wizard    → bootstrap-wizard.html
  ⚙️ Node & Cluster     [id="nav-node-cluster"]
      Node Management     → node-management.html
      Cluster Management  → cluster-management.html
  📨 Messaging          [id="nav-messaging"]
      Topic Management    → topic-management.html
      Produce & Consume   → produce-consume.html
      Consumer Groups     → consumer-groups.html
  🛡️ Reliability        [id="nav-reliability"]
      Dead Letter Queue   → dead-letter-queue.html
      Saga & Outbox       → saga-outbox.html
      Schema Registry     → schema-registry.html
  👥 Multi-Tenancy      [id="nav-tenancy"]
      Tenant Management   → tenant-management.html
  📊 Observability      [id="nav-observability"]
      Health & Metrics    → health-metrics.html
  🗄️ Storage            [id="nav-storage"]
      Storage Management  → storage-management.html
      Storage Providers   → storage-providers.html
  🖥️ Developer Tools    [id="nav-devtools"]
      Interactive REPL    → interactive-repl.html
      Configuration Ref.  → configuration-reference.html
  🚢 Deployment         [id="nav-deployment"]
      Packaging & Dist.   → packaging-distribution.html
      Docker & Kubernetes → docker-kubernetes.html
  📖 Reference          [id="nav-reference"]
      API Reference       → api-reference.html
      Best Practices      → best-practices.html
      Examples            → examples.html
```

`createNavigationMapping()` must return entries for every page filename so the active
state and open-section logic works correctly.

### `Help\_template.html`

Exact structural copy of BeepDM `_template.html`. Replace only:

- Page `<title>` → `Beep Streaming Platform — Page Name`
- `documentation-footer` copyright → `© 2025 The Tech Idea — Beep Streaming Platform`
- `<link rel="stylesheet">` href → `sphinx-style.css` (relative, same folder)
- `<script src>` → `navigation.js` (relative, same folder)

---

## Deliverables — HTML Content Pages (22 files)

All pages use `_template.html` anatomy:

```html
<head>
  <link rel="stylesheet" href="sphinx-style.css">
  <link rel="stylesheet" href="https://cdnjs.cloudflare.com/ajax/libs/prism/1.29.0/themes/prism-tomorrow.min.css">
  <link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/bootstrap-icons@1.10.5/font/bootstrap-icons.css">
  <link href="https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700&display=swap" rel="stylesheet">
</head>
<body>
  <button class="mobile-menu-toggle" onclick="toggleSidebar()">☰</button>
  <button class="theme-toggle" onclick="toggleTheme()"><i class="bi bi-moon-fill"></i></button>
  <div class="container">
    <aside class="sidebar" id="sidebar"></aside>
    <main class="content">
      <div class="content-wrapper">
        <nav class="breadcrumb-nav">Home › Section › Page</nav>
        <div class="page-header">
          <h1>Page Title</h1>
          <p class="page-subtitle">One-line description</p>
        </div>
        <!-- sections -->
        <div class="nav-links">
          <a href="prev.html"><i class="bi bi-arrow-left"></i> Prev</a>
          <a href="next.html">Next <i class="bi bi-arrow-right"></i></a>
        </div>
        <footer class="documentation-footer">© 2025 The Tech Idea</footer>
      </div>
    </main>
  </div>
  <script src="navigation.js"></script>
  <script src="https://cdnjs.cloudflare.com/ajax/libs/prism/1.29.0/components/prism-core.min.js"></script>
  <script src="https://cdnjs.cloudflare.com/ajax/libs/prism/1.29.0/plugins/autoloader/prism-autoloader.min.js"></script>
</body>
```

---

### Page Inventory

#### `index.html` — Landing Page

- Banner: Platform name, tagline ("Event streaming for .NET — embedded, cross-platform, production-ready")
- Feature-grid (8 cards, one per major capability):

| Icon | Title | Description |
|---|---|---|
| `bi-hdd-network` | Node & Cluster | Start nodes, form clusters, manage topology |
| `bi-chat-square-dots` | Topics | CRUD topics, set retention, YAML import/export |
| `bi-arrow-repeat` | Produce & Consume | Resilient producers, consumer groups, load generator |
| `bi-shield-check` | Reliability | Dead-letter queue, saga/outbox, schema registry |
| `bi-people` | Multi-Tenancy | Tenant isolation, namespace scoping |
| `bi-activity` | Observability | Health checks, Prometheus metrics |
| `bi-database` | Pluggable Storage | SQLite, LiteDB, SQL Server, PostgreSQL, Redis |
| `bi-terminal` | Developer Tools | REPL shell, bootstrap wizard, CLI scripting |

- Quick-start buttons: "Get Started →", "API Reference →", "Examples →"

---

#### `getting-started.html` — Getting Started

Sections:
1. **Requirements** — .NET 10 SDK, supported OS table (Windows 10+, Ubuntu 20.04+, macOS 12+, Docker 24+)
2. **Installation** — three tabs (download binary / `dotnet tool install` / build from source), PowerShell and Bash snippets
3. **First Run** — `beep-stream init`, explain wizard prompts, show generated `beep-node.json`
4. **Quick Smoke Test** — start node, create topic, publish message, consume, stop — five command blocks
5. **Next Steps** — cards linking to Node Management and Topic Management

---

#### `node-management.html` — Node Management

Sections:
1. **Overview** — what a node is, roles (standalone / seed / peer)
2. **Commands Reference** — table of all `beep-stream node` subcommands with flags and description
3. **Starting a Node** — annotated JSON config block + `node start` output
4. **Daemon Mode** — `--daemon` flag, PID file, log file paths
5. **systemd Service** — complete `.service` unit file block
6. **Windows Service** — `sc create` + `nssm` alternatives
7. **Node Config Schema** — all `beep-node.json` node-level keys
8. **Common Patterns** — single-node dev vs. embedded in-process

---

#### `topic-management.html` — Topic Management

Sections:
1. **Topic Model** — partitions, retention policies, compaction
2. **Commands Reference** — `topic create/list/describe/delete/alter/purge/offsets/import/export`
3. **Creating Topics** — `--partitions`, `--retention-ms`, `--key-schema` flags
4. **YAML Format** — full annotated `topics.yaml` example (code block, language: yaml)
5. **Bulk Import / Export** — round-trip workflow diagram in ASCII art
6. **Altering Topics** — retention changes, adding partitions
7. **Offset Inspection** — `topic offsets` output explained

---

#### `produce-consume.html` — Produce & Consume

Sections:
1. **Architecture** — producer → broker → consumer group diagram
2. **Producer Commands** — `produce` flags: `--topic`, `--key`, `--value`, `--count`, `--interval-ms`
3. **Consumer Commands** — `consume` flags: `--group`, `--from-beginning`, `--max`, `--filter`
4. **Load Generator** — `produce --load-test`, RPS throttle, progress bar output example
5. **C# SDK Usage** — `IBeepStreamProducer` and `IBeepStreamConsumer` code samples
6. **Serialization** — JSON / Avro / Protobuf mode via `--format`
7. **Backpressure & Flow Control** — channel buffer sizes, dropped-message counters

---

#### `cluster-management.html` — Cluster Management

Sections:
1. **Cluster Topology** — seed nodes, peer discovery, gossip
2. **Commands Reference** — `cluster status/join/leave/health/topology/rebalance`
3. **Forming a 3-Node Cluster** — step-by-step with `seed-address` flags
4. **Topology Tree** — example `cluster topology` ASCII output
5. **docker-compose Templates** — full `docker-compose.cluster.yml` (3 replicas) code block
6. **Leader Election** — Raft details, `cluster leader` command
7. **Rebalancing** — when and how to trigger, partition reassignment log

---

#### `consumer-groups.html` — Consumer Groups

Sections:
1. **Concept** — offset ownership, group coordinator, rebalance triggers
2. **Commands Reference** — `group list/describe/lag/reset/delete`
3. **Lag Dashboard** — `group lag --watch` animated output example
4. **Reset Offsets** — `--to-earliest`, `--to-latest`, `--to-offset N`, `--to-datetime`
5. **Multiple Groups on Same Topic** — fan-out pattern
6. **Sticky Partition Assignment** — config flag to enable
7. **Metrics** — `consumer_group_lag` Prometheus gauge

---

#### `dead-letter-queue.html` — Dead Letter Queue

Sections:
1. **What is the DLQ** — automatic routing on max retries exceeded
2. **Commands Reference** — `dlq list/inspect/replay/purge/watch/export`
3. **Inspecting a Failed Message** — annotated JSON output of `dlq inspect <id>`
4. **Replay Workflow** — single message vs. bulk, `--dry-run` flag
5. **DLQ Watch** — real-time stream of failures with `--topic` filter
6. **Configuring Retry Policy** — `maxRetries`, `retryDelayMs`, `backoffMultiplier` in JSON
7. **Exporting for Analysis** — `dlq export --format csv` pipeline to Excel / SQL

---

#### `schema-registry.html` — Schema Registry

Sections:
1. **Why Schema Registry** — prevent incompatible producers breaking consumers
2. **Commands Reference** — `schema register/list/describe/validate/compat/evolve/delete`
3. **Supported Schema Types** — JSON Schema, Avro, Protobuf — feature comparison table
4. **Registering a Schema** — step-by-step with `--type avro --file` flag
5. **Compatibility Levels** — BACKWARD / FORWARD / FULL / NONE — table with examples
6. **Schema Evolution Rules** — allowed vs. breaking changes per level
7. **Validating Messages** — `schema validate --topic orders --file message.json`
8. **C# SDK** — `ISchemaRegistry` interface, `ValidateAsync()` usage code sample

---

#### `saga-outbox.html` — Saga & Outbox

Sections:
1. **Distributed Transaction Patterns** — choreography vs. orchestration, why outbox
2. **Saga Commands** — `saga list/describe/retry/cancel/timeline`
3. **Outbox Commands** — `outbox list/dispatch/stats/replay`
4. **Saga Timeline View** — annotated `saga timeline <id>` output
5. **Implementing a Saga** — `ISagaCoordinator` interface, step wiring code sample
6. **Outbox Guarantees** — at-least-once delivery, idempotency key
7. **Monitoring Stuck Sagas** — `saga list --state stuck`, alert threshold config

---

#### `tenant-management.html` — Tenant Management

Sections:
1. **Multi-Tenancy Model** — namespace isolation, per-tenant storage, quota enforcement
2. **Commands Reference** — `tenant create/list/describe/delete/quota/migrate`
3. **Creating a Tenant** — name, max-topics, max-messages-per-sec flags
4. **Quota Enforcement** — `--max-topics`, `--max-producers`, `--message-rate-limit`
5. **Namespace Scoping** — how topic names are prefixed (`tenantId:topicName`)
6. **Tenant Migration** — moving tenant data between storage backends
7. **C# SDK** — `ITenantManager` interface, injecting tenant context

---

#### `health-metrics.html` — Health & Metrics

Sections:
1. **Health Check Architecture** — `IHealthContributor`, composite result
2. **Commands Reference** — `health status/watch/report/export`
3. **Built-in Health Contributors** — table: Storage, Broker, Cluster, Schema Registry, DLQ
4. **`health watch` Output** — colour-coded live dashboard example
5. **Prometheus Integration** — enabling HTTP metrics server (`--metrics-port`), scrape config snippet
6. **Key Metrics Reference** — table of all exported metrics: name, type, labels, description
7. **Custom Health Contributors** — `IHealthContributor` implementation code sample
8. **Alerting** — Grafana dashboard JSON snippet for core alerts

---

#### `storage-management.html` — Storage Management

Sections:
1. **Storage Architecture** — `IStorageProvider` abstraction, provider discovery
2. **Commands Reference** — `storage status/switch/migrate/backup/restore/info`
3. **Switching Providers** — `storage switch --provider SqlServer` walkthrough
4. **Live Migration** — how `storage migrate` works (read-old, write-new, verify, cutover)
5. **Backup & Restore** — `--output-dir`, compression, point-in-time restore
6. **Storage Info** — `storage info` JSON output explained
7. **Performance Tuning per Provider** — connection pool, page size, WAL mode

---

#### `storage-providers.html` — Storage Provider Reference

Sections:
1. **Provider Comparison Table**

| Feature | SQLite | LiteDB | SQL Server | PostgreSQL | Redis |
|---|---|---|---|---|---|
| Embedded | ✅ | ✅ | ❌ | ❌ | ❌ |
| Zero config | ✅ | ✅ | ❌ | ❌ | ❌ |
| ACID | ✅ | ✅ | ✅ | ✅ | ❌ |
| Clustering | ❌ | ❌ | ✅ | ✅ | ✅ |
| Max message size | 1 GB | 16 MB | 2 GB | 1 GB | 512 MB |
| Best for | Dev/test | Small embedded | Enterprise | Cloud-native | Pub/sub cache |

2. **SQLite Provider** — config keys, WAL mode, performance tips, limitations
3. **LiteDB Provider** — BSON format, journal mode, thread safety
4. **SQL Server Provider** — connection string patterns, schema migration, index recommendations
5. **PostgreSQL Provider** — `LISTEN/NOTIFY`, partitioned tables, `pg_partman`
6. **Redis Provider** — Streams vs. Lists, `XADD/XREAD`, TTL strategy, cluster mode
7. **Implementing a Custom Provider** — `IStorageProvider` interface walkthrough

---

#### `interactive-repl.html` — Interactive REPL

Sections:
1. **Launching the REPL** — `beep-stream repl`, prompt anatomy
2. **Built-in Commands** — table: `.help`, `.history`, `.clear`, `.exit`, `.set`, `.run`
3. **Tab Completion** — context-aware completions, `<Tab>` twice to list options
4. **Command History** — up/down arrows, `history search`, `.history clear`
5. **`.beep` Script Files** — format, `--quiet` mode, exit codes
6. **Running Scripts** — `beep-stream run my-script.beep` examples
7. **Piping & Redirection** — `| jq`, `> output.json` patterns on Windows and Linux
8. **REPL Variables** — `.set TOPIC orders`, variable expansion in commands

---

#### `bootstrap-wizard.html` — Bootstrap Wizard

Sections:
1. **Overview** — when to use `beep-stream init` vs. manual JSON editing
2. **Wizard Walkthrough** — annotated screenshot-style code block of interactive prompts
3. **Preset Profiles** — table: `minimal`, `dev-cluster`, `prod-cluster`, `docker-single`, `docker-cluster`
4. **Generated Files** — `beep-node.json`, `topics.yaml`, `docker-compose.yml` explained
5. **Non-Interactive Mode** — `beep-stream init --preset prod-cluster --non-interactive --output ./config`
6. **Customising a Preset** — override individual preset keys with `--set` flags
7. **Re-Running the Wizard** — `--update` flag to merge changes into existing config

---

#### `packaging-distribution.html` — Packaging & Distribution

Sections:
1. **Release Artefacts** — self-contained binaries, NuGet tool package, Docker images
2. **Self-Contained Binaries** — `dotnet publish` command for each RID, output paths
3. **NuGet Tool Package** — `dotnet tool install -g Beep.Stream.Cli`, PATH setup
4. **Docker Images** — available tags (`latest`, `slim`, `alpine`), image size comparison table
5. **Docker Pull & Run** — `docker run` one-liner with env vars and volume mounts
6. **docker-compose Single Node** — full `docker-compose.yml` block
7. **docker-compose 3-Node Cluster** — full `docker-compose.cluster.yml` block
8. **GitHub Actions CI/CD** — full `release.yml` workflow YAML (matrix RID, push Docker, publish NuGet)
9. **Windows Installer** — `winget install` command once published to winget-pkgs

---

#### `configuration-reference.html` — Configuration Reference

Sections:
1. **Config File Location** — search order: `./beep-node.json`, `~/.beep/beep-node.json`, env var `BEEP_CONFIG`
2. **Full Schema** — annotated JSON block with every key, type, default, and description
3. **Environment Variable Overrides** — table: env var → config path mapping
4. **Logging Config** — `logLevel`, `logFile`, `maxLogFileSizeMb`, rolling policy
5. **Network Config** — `bindAddress`, `port`, `advertisedAddress`, TLS config keys
6. **Storage Config** — `storageProvider`, `connectionString`, provider-specific keys
7. **Cluster Config** — `seedAddresses`, `raftElectionTimeoutMs`, `gossipIntervalMs`
8. **Security Config** — `authEnabled`, `tlsCertFile`, `tlsKeyFile`, API token config
9. **Validation** — `beep-stream config validate` command output on error

---

#### `docker-kubernetes.html` — Docker & Kubernetes

Sections:
1. **Docker Single Node** — `Dockerfile` listing, `docker run` with volume and port mapping
2. **Docker Compose — Single Node** — full `docker-compose.yml`
3. **Docker Compose — 3-Node Cluster** — full `docker-compose.cluster.yml` with health-check
4. **Kubernetes Basics** — `Deployment` + `Service` YAML for single node
5. **Kubernetes StatefulSet** — 3-replica StatefulSet + headless `Service` for cluster
6. **ConfigMap for beep-node.json** — mounting config as a ConfigMap volume
7. **Persistent Volume Claim** — SQLite and LiteDB storage on a PVC
8. **Horizontal Pod Autoscaler** — HPA YAML based on custom metrics via Prometheus adapter
9. **Helm Chart** — chart structure, `values.yaml` key overrides (once chart is published)

---

#### `api-reference.html` — API Reference

Sections:
1. **Namespace Overview** — `TheTechIdea.Beep.StreamingEvents.*` namespace tree
2. **Core Interfaces** — table with link-style descriptions:

| Interface | Namespace | Purpose |
|---|---|---|
| `IBeepStreamNode` | Core | Node lifecycle, start/stop/status |
| `IBeepStreamBroker` | Core | Topic management, produce/consume |
| `IBeepStreamConsumer` | Core | Consumer group membership, message polling |
| `IBeepStreamProducer` | Core | Publishing messages with acks |
| `IStorageProvider` | Storage | CRUD on messages, topics, offsets |
| `ISchemaRegistry` | Schema | Register, validate, evolve schemas |
| `IHealthContributor` | Health | Pluggable health check contributors |
| `ITenantManager` | Tenancy | Tenant lifecycle and quota management |
| `ISagaCoordinator` | Saga | Orchestrate distributed sagas |
| `IOutboxDispatcher` | Outbox | Reliable outbox-pattern dispatch |

3. **DI Registration** — `services.AddBeepStreaming(options => { ... })` code sample
4. **Key Configuration Options** — `BeepStreamOptions` property table
5. **Event Model** — `StreamMessage<T>` properties, `MessageHeaders` dictionary
6. **Error Handling** — exception hierarchy, `BeepStreamException` subclasses
7. **Extension Points** — custom storage, custom health contributors, custom serializers

---

#### `best-practices.html` — Best Practices

Sections:
1. **General Principles** — idempotent consumers, schema-first design, monitor lag
2. **Topic Design** — naming conventions, partition count guidelines, retention policy matrix
3. **Producer Patterns** — batching, acks, retries, key selection, ordering guarantees
4. **Consumer Patterns** — group sizing, commit strategies (auto vs. manual), poison pill handling
5. **DLQ Strategy** — always configure DLQ, replay automation, alert on non-zero DLQ depth
6. **Schema Evolution** — use BACKWARD compat by default, never delete required fields
7. **Storage Selection** — decision tree (embedded dev → SQLite; small prod → LiteDB; enterprise → PostgreSQL)
8. **Cluster Sizing** — 3-node minimum for HA, odd-number quorum, network latency limits
9. **Anti-Patterns** — one consumer per partition over-partitioning, synchronous consumers, no monitoring
10. **Security** — enable TLS in prod, rotate API tokens, restrict bind address

---

#### `examples.html` — Code Examples

Sections:
1. **Hello World** — start node, create topic, publish 1 message, consume it — full C# program
2. **High-Throughput Producer** — batched async publish with `IBeepStreamProducer`, 10 000 msg/s example
3. **Durable Consumer Group** — manual offset commit, exactly-once semantics pattern
4. **Schema-Validated Pipeline** — register schema, produce with validation, consumer rejects invalid
5. **DLQ Replay Automation** — background service that polls DLQ and replays on schedule
6. **Multi-Tenant App** — `ITenantManager`, per-tenant topic namespace injection
7. **Saga Choreography** — order-created → payment-requested → fulfillment-triggered saga steps
8. **Custom Storage Provider** — minimal `IStorageProvider` implementation (in-memory for testing)
9. **Health Check in ASP.NET Core** — `services.AddHealthChecks().AddBeepStreaming()`
10. **REPL Script Automation** — `.beep` script that bootstraps topics and publishes seed data

---

## Navigation Mapping (for `navigation.js`)

```javascript
createNavigationMapping() {
    return {
        'index.html':                    { activeId: 'nav-home',             openSection: null },
        'getting-started.html':          { activeId: 'nav-getting-started-page', openSection: 'nav-getting-started' },
        'bootstrap-wizard.html':         { activeId: 'nav-bootstrap-wizard', openSection: 'nav-getting-started' },
        'node-management.html':          { activeId: 'nav-node-management',  openSection: 'nav-node-cluster' },
        'cluster-management.html':       { activeId: 'nav-cluster-management', openSection: 'nav-node-cluster' },
        'topic-management.html':         { activeId: 'nav-topic-management', openSection: 'nav-messaging' },
        'produce-consume.html':          { activeId: 'nav-produce-consume',  openSection: 'nav-messaging' },
        'consumer-groups.html':          { activeId: 'nav-consumer-groups',  openSection: 'nav-messaging' },
        'dead-letter-queue.html':        { activeId: 'nav-dlq',              openSection: 'nav-reliability' },
        'saga-outbox.html':              { activeId: 'nav-saga-outbox',      openSection: 'nav-reliability' },
        'schema-registry.html':          { activeId: 'nav-schema-registry',  openSection: 'nav-reliability' },
        'tenant-management.html':        { activeId: 'nav-tenant-management', openSection: 'nav-tenancy' },
        'health-metrics.html':           { activeId: 'nav-health-metrics',   openSection: 'nav-observability' },
        'storage-management.html':       { activeId: 'nav-storage-management', openSection: 'nav-storage' },
        'storage-providers.html':        { activeId: 'nav-storage-providers', openSection: 'nav-storage' },
        'interactive-repl.html':         { activeId: 'nav-repl',             openSection: 'nav-devtools' },
        'configuration-reference.html':  { activeId: 'nav-config-ref',       openSection: 'nav-devtools' },
        'packaging-distribution.html':   { activeId: 'nav-packaging',        openSection: 'nav-deployment' },
        'docker-kubernetes.html':        { activeId: 'nav-docker-k8s',       openSection: 'nav-deployment' },
        'api-reference.html':            { activeId: 'nav-api-reference',    openSection: 'nav-reference' },
        'best-practices.html':           { activeId: 'nav-best-practices',   openSection: 'nav-reference' },
        'examples.html':                 { activeId: 'nav-examples',         openSection: 'nav-reference' },
    };
}
```

---

## Page Sequence (nav-links prev/next order)

```
index → getting-started → bootstrap-wizard
      → node-management → cluster-management
      → topic-management → produce-consume → consumer-groups
      → dead-letter-queue → saga-outbox → schema-registry
      → tenant-management
      → health-metrics
      → storage-management → storage-providers
      → interactive-repl → configuration-reference
      → packaging-distribution → docker-kubernetes
      → api-reference → best-practices → examples
```

---

## Implementation Order

| Day | Tasks |
|---|---|
| Day 1 | `sphinx-style.css`, `navigation.js`, `_template.html` |
| Day 2 | `index.html`, `getting-started.html`, `bootstrap-wizard.html`, `node-management.html`, `cluster-management.html` |
| Day 3 | `topic-management.html`, `produce-consume.html`, `consumer-groups.html`, `dead-letter-queue.html`, `saga-outbox.html`, `schema-registry.html` |
| Day 4 | `tenant-management.html`, `health-metrics.html`, `storage-management.html`, `storage-providers.html`, `interactive-repl.html`, `configuration-reference.html` |
| Day 5 | `packaging-distribution.html`, `docker-kubernetes.html`, `api-reference.html`, `best-practices.html`, `examples.html` + cross-link audit + dark theme smoke test + mobile test |

---

## Deliverables Checklist

**Shared assets (3)**
- [ ] `Help\sphinx-style.css`
- [ ] `Help\navigation.js`
- [ ] `Help\_template.html`

**HTML pages (22)**
- [ ] `Help\index.html`
- [ ] `Help\getting-started.html`
- [ ] `Help\node-management.html`
- [ ] `Help\cluster-management.html`
- [ ] `Help\topic-management.html`
- [ ] `Help\produce-consume.html`
- [ ] `Help\consumer-groups.html`
- [ ] `Help\dead-letter-queue.html`
- [ ] `Help\saga-outbox.html`
- [ ] `Help\schema-registry.html`
- [ ] `Help\tenant-management.html`
- [ ] `Help\health-metrics.html`
- [ ] `Help\storage-management.html`
- [ ] `Help\storage-providers.html`
- [ ] `Help\interactive-repl.html`
- [ ] `Help\configuration-reference.html`
- [ ] `Help\packaging-distribution.html`
- [ ] `Help\docker-kubernetes.html`
- [ ] `Help\api-reference.html`
- [ ] `Help\best-practices.html`
- [ ] `Help\examples.html`
- [ ] `Help\bootstrap-wizard.html`

**Total**: 25 files

---

## Acceptance Criteria

1. `Help\index.html` opens correctly in Chrome, Firefox, and Edge opened from the filesystem (`file://`) without a web server
2. Dark / light theme toggle works and persists across page navigation (`localStorage`)
3. Sidebar navigation correctly highlights the active page and opens the right collapsible section
4. Prism.js highlights C# and JSON/YAML code blocks (language classes applied correctly)
5. All internal `<a href="">` links resolve to existing files — no 404s
6. Mobile: sidebar collapses and can be toggled with the hamburger button
7. Every page has correct breadcrumb navigation (`Home › Section › Page`)
8. Every page has functioning `nav-links` prev/next arrows
9. Feature-grid on `index.html` renders all 8 cards with icons and descriptions
10. Copyright footer on every page reads `© 2025 The Tech Idea — Beep Streaming Platform`
