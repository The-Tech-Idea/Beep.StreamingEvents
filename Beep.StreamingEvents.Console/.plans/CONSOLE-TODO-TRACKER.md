# Beep.StreamingEvents.Console — Master TODO Tracker

**Project**: `Beep.StreamingEvents.Console`  
**Target Framework**: net10.0 (cross-platform: win-x64, linux-x64, linux-arm64, osx-x64, osx-arm64)  
**Assembly Name**: `beep-stream`  
**CLI Framework**: Spectre.Console + Spectre.Console.Cli + Microsoft.Extensions.Hosting  
**R3 Service Interface**: `IStreamingAdminService` (56 new methods across 7 domains)

---

## R3 Alignment Notes

This tracker covers all 23 phases of the `beep-stream` CLI tool:
- **Phases 0–15** ✅ Complete — baseline CLI matching all original `IStreamingAdminService` domains
- **Phases 16–22** ⬜ Not started — R3 expansion: Connectors, Geo-Replication, KV/Object Store, Rate Limits/Quotas/Scheduling, BeepQL, Functions, Encryption

The CLI exposes every admin operation as both a **one-shot headless command** and an **interactive REPL** command.

---

## Architecture Overview

```
beep-stream (no args)        → Interactive REPL (BeepRepl.cs)
beep-stream daemon           → Long-running IHost daemon (DaemonHost.cs)
beep-stream <cmd> [args...]  → One-shot headless via Spectre.Console.Cli
```

**Rendering Pipeline**: All output goes through typed `*Renderer.cs` classes in `Rendering/`  
**Tab Completion**: `Repl/TabCompleter.cs` — all commands must register completions  
**Command dispatch**: `CommandDispatch.cs` + `CommandDispatchAdapter.cs` bridge REPL ↔ CLI

---

## Phase Summary

| Phase | Description | Items | Done | Status |
|-------|-------------|-------|------|--------|
| 00 | Project Foundation | 8 | 8 | ✅ |
| 01 | Node Management | 10 | 10 | ✅ |
| 02 | Topic Management | 13 | 13 | ✅ |
| 03 | Produce / Consume | 7 | 7 | ✅ |
| 04 | Cluster Management | 7 | 7 | ✅ |
| 05 | Consumer Groups | 11 | 11 | ✅ |
| 06 | Dead Letter Queue | 11 | 11 | ✅ |
| 07 | Schema Registry | 7 | 7 | ✅ |
| 08 | Saga / Outbox Monitoring | 5 | 5 | ✅ |
| 09 | Tenant Management | 5 | 5 | ✅ |
| 10 | Health & Metrics | 10 | 10 | ✅ |
| 11 | Storage Management | 6 | 6 | ✅ |
| 12 | Interactive REPL | 11 | 11 | ✅ |
| 13 | Bootstrap Wizard | 9 | 9 | ✅ |
| 14 | Packaging & Distribution | 9 | 9 | ✅ |
| 15 | HTML Documentation | 25 | 25 | ✅ |
| 16 | Connectors Management | 13 | 0 | ⬜ |
| 17 | Geo-Replication | 14 | 0 | ⬜ |
| 18 | KV & Object Store | 15 | 0 | ⬜ |
| 19 | Rate Limits, Quotas & Scheduling | 13 | 0 | ⬜ |
| 20 | Query / BeepQL REPL | 9 | 0 | ⬜ |
| 21 | Stream Functions | 12 | 0 | ⬜ |
| 22 | Encryption Keys | 10 | 0 | ⬜ |
| **Total** | | **240** | **154** | 154/240 |

---

## Global TODO Checklist

### Phase 00 — Project Foundation

- [x] `Beep.StreamingEvents.Console.csproj` — overhaul with multi-runtime, Spectre + MS.Hosting refs
- [x] `Program.cs` — three-mode entry dispatch (REPL / daemon / one-shot)
- [x] `PlatformHost.cs` — `IHost` build with DI registrations for all services
- [x] `DaemonHost.cs` — `IHostedService` lifecycle wrapper
- [x] `CommandDispatch.cs` — root `CommandApp` with all branch registrations
- [x] `CommandDispatchAdapter.cs` — bridge between REPL text and Spectre.Console.Cli invocation
- [x] `Dockerfile` + `docker-compose.yml`
- [x] `docker-compose.cluster.*.yml` — multi-node cluster topologies

---

### Phase 01 — Node Management

- [x] `Commands/Node/NodeStartCommand.cs`
- [x] `Commands/Node/NodeStopCommand.cs`
- [x] `Commands/Node/NodeStatusCommand.cs`
- [x] `Commands/Node/NodeConfigShowCommand.cs`
- [x] `Commands/Node/NodeConfigSetCommand.cs`
- [x] `Commands/Node/NodeResetCommand.cs`
- [x] `Commands/Node/NodeExportCommand.cs`
- [x] `Rendering/NodeStatusRenderer.cs`
- [x] `Config/NodeConfigWriter.cs`
- [x] Register `node` branch in `CommandDispatch.cs`

---

### Phase 02 — Topic Management

- [x] `Commands/Topic/TopicCreateCommand.cs`
- [x] `Commands/Topic/TopicListCommand.cs`
- [x] `Commands/Topic/TopicDescribeCommand.cs`
- [x] `Commands/Topic/TopicDeleteCommand.cs`
- [x] `Commands/Topic/TopicAlterCommand.cs`
- [x] `Commands/Topic/TopicPurgeCommand.cs`
- [x] `Commands/Topic/TopicOffsetsCommand.cs`
- [x] `Commands/Topic/TopicImportCommand.cs`
- [x] `Commands/Topic/TopicExportCommand.cs`
- [x] `Rendering/TopicTableRenderer.cs`
- [x] `Models/TopicDefinitionFile.cs`
- [x] `YamlDotNet` package added to csproj
- [x] All 9 commands registered in root `CommandApp` under `topic` branch

---

### Phase 03 — Produce / Consume

- [x] `Commands/Produce/ProduceCommand.cs` — all produce flags
- [x] `Commands/Consume/ConsumeCommand.cs` — all consume flags + live tail loop
- [x] `Services/LoadGeneratorService.cs` — rate-limited burst producer
- [x] `Services/MessageTemplateEngine.cs` — `{{guid}}`, `{{seq}}`, `{{rand}}`, `{{now}}`
- [x] `Rendering/MessageRenderer.cs` — raw/json/hex/table
- [x] `Rendering/ProduceProgressRenderer.cs` — Spectre live panel
- [x] Register `produce` and `consume` branches

---

### Phase 04 — Cluster Management

- [x] `Commands/Cluster/ClusterStatusCommand.cs`
- [x] `Commands/Cluster/ClusterTopologyCommand.cs`
- [x] `Commands/Cluster/ClusterScaleCommand.cs`
- [x] `Commands/Cluster/ClusterRebalanceCommand.cs`
- [x] `Commands/Cluster/ClusterCapabilityCommand.cs`
- [x] `Rendering/ClusterTopologyRenderer.cs`
- [x] Register `cluster` branch in `CommandDispatch.cs`

---

### Phase 05 — Consumer Groups

- [x] `Commands/ConsumerGroup/CgListCommand.cs`
- [x] `Commands/ConsumerGroup/CgDescribeCommand.cs`
- [x] `Commands/ConsumerGroup/CgLagCommand.cs`
- [x] `Commands/ConsumerGroup/CgResetCommand.cs`
- [x] `Commands/ConsumerGroup/CgSeekCommand.cs`
- [x] `Commands/ConsumerGroup/CgDeleteCommand.cs`
- [x] `Commands/ConsumerGroup/CgPauseCommand.cs`
- [x] `Commands/ConsumerGroup/CgResumeCommand.cs`
- [x] `Commands/ConsumerGroup/CgExportCommand.cs`
- [x] `Rendering/LagDashboardRenderer.cs`
- [x] Register `cg` branch in `CommandDispatch.cs`

---

### Phase 06 — Dead Letter Queue

- [x] `Commands/Dlq/DlqListCommand.cs`
- [x] `Commands/Dlq/DlqInspectCommand.cs`
- [x] `Commands/Dlq/DlqReplayCommand.cs`
- [x] `Commands/Dlq/DlqReplayAllCommand.cs`
- [x] `Commands/Dlq/DlqPurgeCommand.cs`
- [x] `Commands/Dlq/DlqExportCommand.cs`
- [x] `Commands/Dlq/DlqStatsCommand.cs`
- [x] `Commands/Dlq/DlqWatchCommand.cs`
- [x] `Rendering/DlqInspectRenderer.cs`
- [x] `Rendering/DlqReplayProgressRenderer.cs`
- [x] `Rendering/DlqStatsRenderer.cs`

---

### Phase 07 — Schema Registry

- [x] `Commands/Schema/SchemaListCommand.cs`
- [x] `Commands/Schema/SchemaRegisterCommand.cs`
- [x] `Commands/Schema/SchemaGetCommand.cs`
- [x] `Commands/Schema/SchemaDeleteCommand.cs`
- [x] `Commands/Schema/SchemaValidateCommand.cs`
- [x] `Commands/Schema/SchemaCompatCommand.cs`
- [x] `Rendering/SchemaRenderer.cs`

---

### Phase 08 — Saga / Outbox Monitoring

- [x] `Commands/Saga/SagaListCommand.cs`
- [x] `Commands/Saga/SagaHistoryCommand.cs`
- [x] `Commands/Saga/SagaAbortCommand.cs`
- [x] `Commands/Outbox/OutboxStatusCommand.cs`
- [x] `Rendering/OutboxProgressRenderer.cs`
- [x] `Rendering/SagaEventHistoryRenderer.cs` *(combined with above)*

> *Note: Phase 08 counts 5 deliverable items per plan file; SagaEventHistoryRenderer is part of OutboxProgressRenderer deliverable.*

---

### Phase 09 — Tenant Management

- [x] `Commands/Tenant/TenantListCommand.cs`
- [x] `Commands/Tenant/TenantCreateCommand.cs`
- [x] `Commands/Tenant/TenantStatusCommand.cs`
- [x] `Commands/Tenant/TenantRetireCommand.cs`
- [x] `Rendering/TenantStatusRenderer.cs`
- [x] `Rendering/TenantRetireProgressRenderer.cs` *(combined)*

---

### Phase 10 — Health & Metrics

- [x] `Commands/Health/HealthCommand.cs` — `--watch`, `--format json`, `--interval`
- [x] `Commands/Metrics/MetricsCommand.cs` — `--watch`, `--format prometheus|json|table`
- [x] `Commands/Metrics/MetricsServeCommand.cs` — `--port`
- [x] `Services/MetricsCollector.cs`
- [x] `Services/PrometheusExporter.cs`
- [x] `Services/HttpMetricsServer.cs` — `HttpListener` only (no ASP.NET)
- [x] `Health/` — 6 contributor classes
- [x] `Rendering/HealthTableRenderer.cs`
- [x] `Rendering/MetricsDashboardRenderer.cs`
- [x] All commands registered under `health` and `metrics` branches

---

### Phase 11 — Storage Management

- [x] `Commands/Storage/StorageStatusCommand.cs`
- [x] `Commands/Storage/StorageSwitchCommand.cs`
- [x] `Commands/Storage/StorageMigrateCommand.cs`
- [x] `Commands/Storage/StorageBackupCommand.cs`
- [x] `Commands/Storage/StorageRestoreCommand.cs`
- [x] `Config/DockerComposeWriter.cs`

---

### Phase 12 — Interactive REPL

- [x] `Repl/BeepRepl.cs` — main loop
- [x] `Repl/ReplContext.cs` — `use`/`unuse` logic
- [x] `Repl/ReplHistory.cs` — persist to `~/.beep/repl_history.txt`
- [x] `Repl/ReplVariables.cs` — `$VAR` expansion
- [x] `Repl/ReplAliases.cs`
- [x] `Repl/ScriptRunner.cs`
- [x] `Repl/TabCompleter.cs`
- [x] `Repl/WelcomeBanner.cs`
- [x] `Repl/MetaCommands.cs`
- [x] `Commands/Script/ScriptRunCommand.cs`
- [x] `Commands/Script/ScriptValidateCommand.cs`

---

### Phase 13 — Bootstrap Wizard

- [x] `Wizard/WizardRunner.cs`
- [x] `Config/WizardPresets.cs`
- [x] `Config/WizardState.cs`
- [x] `Config/TopologyFileReader.cs`
- [x] `Commands/Init/InitCommand.cs` — `beep-stream init`
- [x] `Commands/Init/InitClusterCommand.cs`
- [x] `Commands/Init/InitSingleNodeCommand.cs`
- [x] `Commands/Init/InitFromFileCommand.cs`
- [x] `Commands/Init/DryRunCommand.cs`

---

### Phase 14 — Packaging & Distribution

- [x] Self-contained single-file publish for win-x64, linux-x64, linux-arm64, osx-x64, osx-arm64
- [x] `Dockerfile` — multi-stage build, non-root user, health check
- [x] `docker-compose.yml` — single-node development setup
- [x] `docker-compose.cluster.*.yml` — 3-node and 5-node topologies
- [x] `templates/beep-stream.service` — systemd unit file
- [x] Shell completion scripts (bash/zsh/fish) generated via `beep-stream completion <shell>`
- [x] `man` page stub for Linux packaging
- [x] Version injection via MSBuild `AssemblyInformationalVersion`
- [x] GitHub Actions publish workflow skeleton

---

### Phase 15 — HTML Documentation

- [x] `docs/index.html` — landing page with all command groups
- [x] Auto-generated command reference (25 command-group doc pages)
- [x] Node, Topic, Produce/Consume, Cluster, CG, DLQ, Schema, Saga, Tenant, Health, Metrics, Storage command pages
- [x] REPL guide page (`docs/repl.html`)
- [x] Bootstrap Wizard guide page
- [x] Architecture overview diagram
- [x] Getting started tutorial
- [x] Docker deployment guide
- [x] Prometheus/metrics integration guide
- [x] Configuration reference (`docs/config-reference.html`)
- [x] `--format` flag reference
- [x] Environment variable reference
- [x] Exit code reference
- [x] FAQ
- [x] Changelog
- [x] `beep-stream help --html` command output pipeline
- [x] Dark mode CSS
- [x] Responsive layout
- [x] Search index (`docs/search.json`)
- [x] Breadcrumb navigation
- [x] Version banner
- [x] Code syntax highlighting (Prism.js)
- [x] Copy-to-clipboard buttons
- [x] CI doc-generation step
- [x] Deploy to GitHub Pages script

---

### Phase 16 — Connectors Management ⬜

**R3 Domain**: `IStreamingAdminService.Connectors` (9 methods)  
**REPL prefix**: `connector`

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

---

### Phase 17 — Geo-Replication ⬜

**R3 Domain**: `IStreamingAdminService.GeoReplication` (10 methods)  
**REPL prefix**: `geo`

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
- [ ] Register `geo` branch in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`

---

### Phase 18 — KV & Object Store ⬜

**R3 Domain**: `IStreamingAdminService.KvStore` + `IStreamingAdminService.ObjectStore` (11 methods)  
**REPL prefix**: `kv`, `object`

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
- [ ] Register `kv` and `object` branches in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`

---

### Phase 19 — Rate Limits, Quotas & Scheduling ⬜

**R3 Domain**: `IStreamingAdminService.RateLimits`, `.Quotas`, `.Scheduling` (8 methods)  
**REPL prefix**: `ratelimit`, `quota`, `schedule`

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
- [ ] Register `ratelimit`, `quota`, and `schedule` branches in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`

---

### Phase 20 — Query / BeepQL REPL ⬜

**R3 Domain**: `IStreamingAdminService.Query` (5 methods) + continuous-query management  
**REPL prefix**: `query`  
**Special**: `QueryInteractiveCommand` launches a nested sub-REPL for iterative BeepQL development

- [ ] `Commands/Query/QueryExecuteCommand.cs`
- [ ] `Commands/Query/QueryExplainCommand.cs`
- [ ] `Commands/Query/QueryInteractiveCommand.cs`
- [ ] `Commands/Query/ContinuousQueryListCommand.cs`
- [ ] `Commands/Query/ContinuousQueryDropCommand.cs`
- [ ] `Rendering/QueryResultRenderer.cs`
- [ ] `Rendering/ExecutionPlanRenderer.cs`
- [ ] Register `query` branch in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`

---

### Phase 21 — Stream Functions ⬜

**R3 Domain**: `IStreamingAdminService.Functions` (8 methods)  
**REPL prefix**: `function`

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

---

### Phase 22 — Encryption Keys ⬜

**R3 Domain**: `IStreamingAdminService.Encryption` (6 methods)  
**REPL prefix**: `encryption`

- [ ] `Commands/Encryption/EncryptionKeyListCommand.cs`
- [ ] `Commands/Encryption/EncryptionKeyGenerateCommand.cs`
- [ ] `Commands/Encryption/EncryptionKeyRotateCommand.cs`
- [ ] `Commands/Encryption/EncryptionKeyDeleteCommand.cs`
- [ ] `Commands/Encryption/EncryptionTopicGetCommand.cs`
- [ ] `Commands/Encryption/EncryptionTopicSetCommand.cs`
- [ ] `Rendering/EncryptionKeyTableRenderer.cs`
- [ ] `Rendering/EncryptionConfigRenderer.cs`
- [ ] Register `encryption` branch in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`

---

## File Naming Conventions

| Pattern | Location | Purpose |
|---------|----------|---------|
| `*Command.cs` | `Commands/{Domain}/` | One-shot Spectre.Console.Cli command |
| `*Renderer.cs` | `Rendering/` | Typed Spectre.Console output renderer |
| `*Service.cs` | `Services/` | Background/support service |
| `*Writer.cs` | `Config/` | Config file writer |
| `Repl*.cs` | `Repl/` | Interactive REPL components |
| `Phase-NN-*.md` | `.plans/` | Per-phase implementation plan |

---

## Rendering Architecture

All CLI output goes through a renderer in `Rendering/`. Direct `AnsiConsole.Write()` calls outside renderers are discouraged.

```
*Command.cs  →  IStreamingAdminService  →  *Renderer.cs  →  AnsiConsole
```

Renderers accept DTOs directly from the core service — no intermediate mapping layer.

---

## Progress Tracker

| Phase | Description | Items | Done | Status |
|-------|-------------|-------|------|--------|
| 00 | Project Foundation | 8 | 8 | ✅ |
| 01 | Node Management | 10 | 10 | ✅ |
| 02 | Topic Management | 13 | 13 | ✅ |
| 03 | Produce / Consume | 7 | 7 | ✅ |
| 04 | Cluster Management | 7 | 7 | ✅ |
| 05 | Consumer Groups | 11 | 11 | ✅ |
| 06 | Dead Letter Queue | 11 | 11 | ✅ |
| 07 | Schema Registry | 7 | 7 | ✅ |
| 08 | Saga / Outbox | 5 | 5 | ✅ |
| 09 | Tenant Management | 5 | 5 | ✅ |
| 10 | Health & Metrics | 10 | 10 | ✅ |
| 11 | Storage Management | 6 | 6 | ✅ |
| 12 | Interactive REPL | 11 | 11 | ✅ |
| 13 | Bootstrap Wizard | 9 | 9 | ✅ |
| 14 | Packaging & Distribution | 9 | 9 | ✅ |
| 15 | HTML Documentation | 25 | 25 | ✅ |
| 16 | Connectors Management | 13 | 0 | ⬜ |
| 17 | Geo-Replication | 14 | 0 | ⬜ |
| 18 | KV & Object Store | 15 | 0 | ⬜ |
| 19 | Rate Limits / Quotas / Scheduling | 13 | 0 | ⬜ |
| 20 | Query / BeepQL | 9 | 0 | ⬜ |
| 21 | Stream Functions | 12 | 0 | ⬜ |
| 22 | Encryption Keys | 10 | 0 | ⬜ |
| **Total** | | **240** | **154** | **154/240 — 64% complete** |

---

*Last updated: Phases 00–15 implemented (154 items ✅). R3 phases 16–22 (86 items across 7 domains: Connectors, Geo-Replication, KV/Object Store, Rate Limits/Quotas/Scheduling, BeepQL, Functions, Encryption) — plans complete, implementation pending.*
