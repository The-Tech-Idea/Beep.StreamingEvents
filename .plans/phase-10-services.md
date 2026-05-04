# Phase 10: Services

**Feature Area:** Retention, Migration, Backup, Lifecycle, Schema, Alerts
**Status:** Planning
**Last Updated:** 2026-05-02

---

## Overview

The services layer provides background services for retention enforcement, storage migration, backup/restore, tenant lifecycle management, schema validation, and alerting. These services run alongside the core streaming engine.

### Key Components
- `RetentionEnforcementService` (periodic retention enforcement)
- `StorageBackupService` / `StorageRestoreService` (backup and restore)
- `StorageMigrationService` / `TierMigrationService` (storage tier migration)
- `TenantLifecycleService` / `TenantRecord` (tenant management)
- `SchemaValidator` / `SchemaSubjectCatalog` (schema validation)
- `WebhookAlertChannel` / `WatchdogAlertBridge` (alerting)
- `PartitionLag` (consumer lag tracking)

---

## Todo Tracker

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Review RetentionEnforcementService | Done | - | - | Simple periodic enforcement loop |
| 2 | Implement StorageBackupService | TODO | High | Phase 02 | Backup topics to external storage |
| 3 | Implement StorageRestoreService | TODO | High | Task 2 | Restore topics from backup |
| 4 | Implement TierMigrationService background loop | TODO | High | Phase 02 | Segment age-based promotion |
| 5 | Implement TenantLifecycleService | TODO | Medium | - | Tenant create/update/delete |
| 6 | Implement SchemaValidator integration | TODO | Medium | Phase 09 | Schema validation on publish |
| 7 | Implement SchemaSubjectCatalog | TODO | Medium | Phase 09 | Schema version tracking |
| 8 | Implement WebhookAlertChannel | TODO | Medium | - | HTTP webhook alerts |
| 9 | Implement WatchdogAlertBridge | TODO | Medium | - | Bridge watchdog to alert system |
| 10 | Add retention enforcement metrics | TODO | Low | Phase 07 | Segments deleted, bytes freed, cycles |
| 11 | Add backup/restore metrics | TODO | Low | Phase 07 | Backup size, duration, success rate |
| 12 | Add tenant lifecycle metrics | TODO | Low | Phase 07 | Tenant count, active/inactive |
| 13 | Add integration tests for retention enforcement | TODO | High | - | Retention policy application |
| 14 | Add integration tests for backup/restore | TODO | High | Task 2, Task 3 | Backup and restore scenarios |
| 15 | Add integration tests for tier migration | TODO | High | Task 4 | Segment promotion lifecycle |
| 16 | Document services configuration guide | TODO | Low | - | Service setup, scheduling, alerting |

---

## Known Issues

| ID | Severity | Description | Location |
|---|---|---|---|
| N/A | Medium | RetentionEnforcementService metrics not wired to OTel | RetentionEnforcementService.cs:21 |

---

## Architecture Notes

- RetentionEnforcementService: PeriodicTimer-based loop, calls ApplyRetentionAsync per topic
- StorageBackupService/RestoreService: Backup topics to external storage (not yet implemented)
- TierMigrationService: Manages tier index, promotes segments based on age thresholds
- TenantLifecycleService: Manages tenant records and stream registry
- SchemaValidator: Validates event payloads against registered schemas
- SchemaSubjectCatalog: Tracks schema subjects and versions
- WebhookAlertChannel: Sends alerts via HTTP webhooks
- WatchdogAlertBridge: Bridges system watchdog to alert system
- PartitionLag: Tracks consumer lag per partition

---

## Acceptance Criteria

- [ ] StorageBackupService implemented and tested
- [ ] StorageRestoreService implemented and tested
- [ ] TierMigrationService background loop running
- [ ] TenantLifecycleService implemented
- [ ] SchemaValidator integrated with publish path
- [ ] SchemaSubjectCatalog implemented
- [ ] WebhookAlertChannel implemented
- [ ] WatchdogAlertBridge implemented
- [ ] Service metrics emitted through OpenTelemetry
- [ ] Integration tests for retention, backup/restore, and migration
- [ ] Services configuration guide published
