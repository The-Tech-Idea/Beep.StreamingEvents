# Beep Streaming Console — Implementation Phases Index

Cross-platform streaming platform CLI (`beep-stream`) — .NET 10, Windows / Linux / macOS / Docker.

---

## Phase Documents

| # | File | Topic | Status |
|---|---|---|---|
| 0 | [Phase-00-Foundation.md](Phase-00-Foundation.md) | Project setup, DI, config schema, Dockerfile | ✅ Complete |
| 1 | [Phase-01-NodeManagement.md](Phase-01-NodeManagement.md) | Node lifecycle, daemon mode, systemd | ✅ Complete |
| 2 | [Phase-02-TopicManagement.md](Phase-02-TopicManagement.md) | Topic CRUD, import/export YAML | ✅ Complete |
| 3 | [Phase-03-ProduceConsume.md](Phase-03-ProduceConsume.md) | Producer/consumer CLI, load generator | ✅ Complete |
| 4 | [Phase-04-ClusterManagement.md](Phase-04-ClusterManagement.md) | Multi-node cluster, topology tree, docker-compose templates | ✅ Complete |
| 5 | [Phase-05-ConsumerGroups.md](Phase-05-ConsumerGroups.md) | Consumer groups, lag dashboard, offset reset | ✅ Complete |
| 6 | [Phase-06-DeadLetterQueue.md](Phase-06-DeadLetterQueue.md) | DLQ inspect, replay, watch, stats | ✅ Complete |
| 7 | [Phase-07-SchemaRegistry.md](Phase-07-SchemaRegistry.md) | Schema register, validate, compat, versions | ✅ Complete |
| 8 | [Phase-08-SagaOutbox.md](Phase-08-SagaOutbox.md) | Saga list/retry/cancel, outbox dispatch | ✅ Complete |
| 9 | [Phase-09-TenantManagement.md](Phase-09-TenantManagement.md) | Tenant lifecycle, stream namespaces | ✅ Complete |
| 10 | [Phase-10-HealthMetrics.md](Phase-10-HealthMetrics.md) | Health checks, Prometheus export, HTTP metrics server | ✅ Complete |
| 11 | [Phase-11-StorageManagement.md](Phase-11-StorageManagement.md) | Provider switch, cross-backend migration, backup/restore | ✅ Complete |
| 12 | [Phase-12-InteractiveREPL.md](Phase-12-InteractiveREPL.md) | REPL shell, history, tab-completion, `.beep` scripts | ✅ Complete |
| 13 | [Phase-13-BootstrapWizard.md](Phase-13-BootstrapWizard.md) | `init` wizard, presets, topology YAML, docker-compose gen | ✅ Complete |
| 14 | [Phase-14-PackagingDistribution.md](Phase-14-PackagingDistribution.md) | Self-contained binaries, multi-arch Docker, GitHub Actions CI/CD | ✅ Complete |
| 15 | [Phase-15-HtmlDocumentation.md](Phase-15-HtmlDocumentation.md) | Full HTML help documentation site (Sphinx-style, 25 files) | ✅ Complete |
| **16** | [Phase-16-Connectors.md](Phase-16-Connectors.md) | **R3** Source/sink connector lifecycle CLI | ⬜ Not started |
| **17** | [Phase-17-GeoReplication.md](Phase-17-GeoReplication.md) | **R3** Remote clusters, replication policies, failover | ⬜ Not started |
| **18** | [Phase-18-KvObjectStore.md](Phase-18-KvObjectStore.md) | **R3** KV bucket + object bucket + key-level ops | ⬜ Not started |
| **19** | [Phase-19-RateLimitsQuotas.md](Phase-19-RateLimitsQuotas.md) | **R3** Client rate limits, tenant quotas, scheduling | ⬜ Not started |
| **20** | [Phase-20-QueryBeepQL.md](Phase-20-QueryBeepQL.md) | **R3** Interactive BeepQL console + continuous queries | ⬜ Not started |
| **21** | [Phase-21-Functions.md](Phase-21-Functions.md) | **R3** Serverless function deploy/manage/monitor | ⬜ Not started |
| **22** | [Phase-22-Encryption.md](Phase-22-Encryption.md) | **R3** Key management + per-topic encryption config | ⬜ Not started |

**Progress: 16/23 phases complete — 7 R3 phases remaining**

---

## Dependency Order

```
Phase 0 (Foundation) ✅
  └── Phase 1 (Node Management) ✅
        └── Phase 2 (Topic Management) ✅
              ├── Phase 3 (Produce/Consume) ✅
              │     └── Phase 5 (Consumer Groups) ✅
              │           └── Phase 6 (DLQ) ✅
              ├── Phase 4 (Cluster) ✅
              ├── Phase 7 (Schema Registry) ✅
              ├── Phase 8 (Saga & Outbox) ✅
              ├── Phase 9 (Tenants) ✅
              │     └── Phase 19 (Rate Limits/Quotas) ⬜ R3
              ├── Phase 11 (Storage Management) ✅
              │     └── Phase 10 (Health & Metrics) ✅
              │           └── Phase 12 (REPL) ✅
              │                 └── Phase 13 (Wizard) ✅
              │                       └── Phase 14 (Packaging) ✅
              │                             └── Phase 15 (Documentation) ✅
              ├── Phase 16 (Connectors) ⬜ R3
              ├── Phase 17 (Geo-Replication) ⬜ R3
              ├── Phase 18 (KV/Object Store) ⬜ R3
              ├── Phase 20 (Query/BeepQL) ⬜ R3
              ├── Phase 21 (Functions) ⬜ R3
              └── Phase 22 (Encryption) ⬜ R3
```

Phases 5–11 can be developed in parallel once Phase 2–3 are stable.

---

## Command Surface Summary

| Branch | Phase | Commands |
|---|---|---|
| `node` | 1 | start, stop, status, config show/set, reset, export |
| `topic` | 2 | create, list, describe, delete, alter, purge, offsets, import, export |
| `produce` | 3 | (root command) |
| `consume` | 3 | (root command) |
| `cluster` | 4 | init, join, status, nodes list/add/remove, leader, rebalance, failover, topology |
| `cg` | 5 | list, describe, delete, reset, seek, lag, watch, members |
| `dlq` | 6 | list, inspect, replay, purge, watch, stats |
| `schema` | 7 | list, get, register, validate, compat, versions, delete, export, import |
| `saga` | 8 | list, describe, cancel, retry, watch, stats |
| `outbox` | 8 | pending, dispatch, abandon, stats |
| `tenant` | 9 | list, describe, register, suspend, activate, retire, streams, events |
| `health` | 10 | (root command, `--watch`) |
| `metrics` | 10 | (root command, `--watch`, `--format`, `serve`) |
| `storage` | 11 | status, switch, migrate, verify, init, backup, restore, list-providers |
| *(REPL)* | 12 | help, history, use, run, set, alias, time, clear, exit |
| `init` | 13 | (root command, `--preset`, `--from`, `--docker`, `--dry-run`) |

---

## Key Technology Choices

| Concern | Choice | Rationale |
|---|---|---|
| CLI framework | `Spectre.Console.Cli` | Type-safe commands, built-in help generation |
| UI rendering | `Spectre.Console` | Tables, progress bars, live updates, cross-platform |
| DI + hosting | `Microsoft.Extensions.Hosting` | Consistent with .NET ecosystem |
| Config | `Microsoft.Extensions.Configuration` | Layered JSON / env / CLI |
| REPL readline | `ReadLine` | Cross-platform history + tab-completion |
| YAML | `YamlDotNet` | Topic/schema/topology file I/O |
| Schema validation | `JsonSchema.Net` | JSON Schema draft 2020-12 |
| HTTP metrics | `System.Net.HttpListener` | No ASP.NET dependency; lightweight |
| Packaging | `dotnet publish --self-contained` | Single-file, no runtime required |
| CI/CD | GitHub Actions | Multi-platform matrix + GHCR Docker |
