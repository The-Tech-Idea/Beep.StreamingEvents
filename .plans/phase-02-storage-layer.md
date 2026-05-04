# Phase 02: Storage Layer

**Feature Area:** Storage Providers, Tiered Storage, Object Store
**Status:** Planning
**Last Updated:** 2026-05-02

---

## Overview

The storage layer provides persistent event storage with tiered migration capabilities. It includes the core storage provider interface, file-based implementation, tiered read routing, and blob object store abstractions.

### Key Components
- `IStreamStorageProvider` interface
- `FileBasedStorageProvider` (built-in)
- `StorageBackedBrokerAdapter` (bridges storage to broker)
- `TieredReadRouter` (decorator for tier-aware reads)
- `ITierMigrationService` (hot/warm/cold/archive migration)
- `IBlobObjectStore` / `BeepObjectStore` (object store abstraction)
- `StorageBackedOffsetStore` (consumer offset persistence)

---

## Todo Tracker

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Audit FileBasedStorageProvider segment management | TODO | Medium | - | Segment rotation, index intervals |
| 2 | Review TieredReadRouter read path (hot fallback, tier lookup) | TODO | Medium | - | Verify tier index consistency |
| 3 | Implement tier migration background service | TODO | High | Phase 10 | Segment age-based promotion |
| 4 | Add cold tier provider support (S3/Azure Blob) | TODO | High | Phase 03 | External blob storage integration |
| 5 | Add archive tier provider support (Glacier/Cool) | TODO | Medium | Task 4 | Long-term archival |
| 6 | Implement segment compression on migration | TODO | Low | Task 3 | CompressOnMigrate config option |
| 7 | Add migration verification (checksum validation) | TODO | Medium | Task 6 | VerifyAfterMigration config option |
| 8 | Implement blob object store for external providers | TODO | High | Task 4 | IBlobObjectStore implementations |
| 9 | Add storage provider metrics (bytes written, read latency) | TODO | Low | Phase 07 | Instrument storage operations |
| 10 | Implement storage provider recovery on restart | TODO | High | - | Topic hydration from persisted state |
| 11 | Add integration tests for tiered storage reads | TODO | High | Task 3 | Cross-tier read scenarios |
| 12 | Add integration tests for tier migration | TODO | Medium | Task 3 | Segment promotion lifecycle |
| 13 | Document storage provider extension guide | TODO | Low | - | For custom provider development |

---

## Known Issues

| ID | Severity | Description | Location |
|---|---|---|---|
| N/A | Medium | TieredReadRouter swallows read errors and returns empty | TieredReadRouter.cs:123 |
| N/A | Medium | Hot segment registration bypassed when provider implements IHotSegmentCatalog | TieredReadRouter.cs:74 |

---

## Architecture Notes

- StorageBackedBrokerAdapter wraps IStreamStorageProvider and adds real-time notification channels
- TieredReadRouter decorates hot provider and delegates to ITierMigrationService for cold reads
- Tier levels: Hot (memory/disk) -> Warm -> Cold (object store) -> Archive (cold storage)
- Segment tracking via HotSegmentDescriptor and TierIndex
- Blob object store provides claim-check pattern for large payloads

---

## Acceptance Criteria

- [ ] Tier migration service runs on configurable schedule
- [ ] Cold and archive tier providers implemented
- [ ] Segment compression and verification working
- [ ] Blob object store supports external providers
- [ ] Storage recovery on restart verified
- [ ] Integration tests for cross-tier reads and migration
- [ ] Storage provider extension documentation published
