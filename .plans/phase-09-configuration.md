# Phase 09: Configuration

**Feature Area:** Provider Model, Config Parsing, Validation
**Status:** Planning
**Last Updated:** 2026-05-02

---

## Overview

The configuration system provides Kafka-style .properties file parsing, typed configuration objects, and a pluggable provider model with self-registration. It supports 16+ concern areas with provider name resolution and validation.

### Key Components
- `BeepStreamConfigFile` (partial: .cs, .IO.cs, .Json.cs, .Keys.cs, .Legacy.cs, .ProviderNames.cs)
- `BeepStreamingOptions` (typed options bundle)
- `BeepStreamHostConfiguration` (host builder integration)
- Provider factory registry with [ModuleInitializer] self-registration
- Per-concern provider resolution (storage, checkpoint, idempotency, etc.)
- Configuration validation with issue reporting

---

## Todo Tracker

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Review BeepStreamConfigFile parsing and validation | Done | - | - | Comprehensive .properties parser |
| 2 | Review provider factory registration and resolution | Done | - | - | Self-registration via ModuleInitializer |
| 3 | Implement Redis provider package | TODO | High | - | Beep.StreamingEvents.Redis NuGet |
| 4 | Implement SQL Server provider package | TODO | High | - | Beep.StreamingEvents.SqlServer NuGet |
| 5 | Implement PostgreSQL provider package | TODO | High | - | Beep.StreamingEvents.Postgres NuGet |
| 6 | Add provider package discovery via assembly scanning | TODO | Medium | - | Auto-discover provider assemblies |
| 7 | Implement configuration hot-reload | TODO | Medium | - | Watch config file for changes |
| 8 | Add environment variable override support | TODO | Medium | - | BEEP_* env vars override config |
| 9 | Implement configuration schema validation | TODO | Low | - | JSON schema for config files |
| 10 | Add configuration migration tool | TODO | Low | - | Migrate legacy storage.type to storage.provider |
| 11 | Add integration tests for config parsing | TODO | Medium | - | Duration parsing, typed getters, validation |
| 12 | Add integration tests for provider resolution | TODO | High | Task 3, Task 4, Task 5 | Provider factory resolution |
| 13 | Document configuration reference guide | TODO | Low | - | All config keys, provider setup |
| 14 | Document provider development guide | TODO | Low | - | IBeepStreamProviderFactory implementation |

---

## Known Issues

| ID | Severity | Description | Location |
|---|---|---|---|
| N/A | Medium | Planned providers (redis, sqlserver, postgres) not implemented | BeepStreaming.cs:391 |

---

## Architecture Notes

- BeepStreamConfigFile: Kafka-style .properties parser with typed getters/setters
- Duration parsing: ms, s, m, h, d suffixes or plain milliseconds
- Provider registry: ConcurrentDictionary<string, IBeepStreamProviderFactory>
- Built-in providers: memory, file
- Planned providers: redis, sqlserver, postgres
- Provider concerns: storage, checkpoint, idempotency, dlq, outbox, dlq.reprocessor, leader.election, event.store, payload.store, saga.store, offset.seeker, schema.registry, lock, lag.monitor, tenant.registry, snapshot.store
- Validation: Validates provider names, tier thresholds, file storage settings, SQLite/LiteDB connection strings
- Config merging: Later values win, supports MergeAll for multiple configs

---

## Acceptance Criteria

- [ ] Redis provider package implemented and tested
- [ ] SQL Server provider package implemented and tested
- [ ] PostgreSQL provider package implemented and tested
- [ ] Provider package discovery via assembly scanning
- [ ] Configuration hot-reload implemented
- [ ] Environment variable override support
- [ ] Integration tests for config parsing and provider resolution
- [ ] Configuration reference guide published
- [ ] Provider development guide published
