# Master Todo Tracker

**Project:** Beep.StreamingEvents
**Last Updated:** 2026-05-02
**Total Tasks:** 147

---

## Summary by Phase

> Web admin workflow-centered page revision is tracked separately in `phase-11-web-workflow-centered-pages.md` because it spans `Components/Pages`, page-specific domain services, and navigation/copy cleanup rather than the core runtime phases below.

| Phase | Feature Area | Total Tasks | Done | TODO | Critical | High | Medium | Low |
|---|---|---|---|---|---|---|---|---|
| 01 | Core Streaming | 12 | 1 | 11 | 0 | 3 | 5 | 4 |
| 02 | Storage Layer | 13 | 0 | 13 | 0 | 4 | 4 | 5 |
| 03 | Connectors | 15 | 1 | 14 | 0 | 4 | 6 | 5 |
| 04 | Sagas | 14 | 1 | 13 | 4 | 2 | 4 | 4 |
| 05 | Scheduling | 12 | 1 | 11 | 2 | 3 | 3 | 4 |
| 06 | Rate Limiting | 13 | 1 | 12 | 1 | 4 | 4 | 4 |
| 07 | Telemetry | 14 | 1 | 13 | 0 | 5 | 4 | 5 |
| 08 | BeepQL | 15 | 1 | 14 | 1 | 5 | 4 | 5 |
| 09 | Configuration | 14 | 2 | 12 | 0 | 3 | 4 | 5 |
| 10 | Services | 16 | 1 | 15 | 0 | 5 | 5 | 6 |
| **Total** | | **147** | **10** | **137** | **8** | **38** | **43** | **48** |

---

## Critical Priority Tasks (8)

| # | Phase | Task | Dependencies | Notes |
|---|---|---|---|---|
| 1 | 04 | Persist correlation index to saga state store | - | P6-03 G-1/G-6: lost on restart |
| 2 | 04 | Rebuild correlation index on startup from state store | Task 1 | Scan Running/WaitingForReply sagas |
| 3 | 04 | Implement self-scheduling timeout monitor | - | P6-03 G-3: host must call externally |
| 4 | 05 | Implement WAL replay on startup from __scheduled_{topic} | - | R3-P5-01 P-31: pending messages lost |
| 5 | 06 | Wire quota checks into producer interceptor chain | Phase 01 | R3-P5-04 G-5: no runtime binding |
| 6 | 06 | Wire quota checks into topic creation path | Phase 01 | CheckTopicCreation enforcement |
| 7 | 08 | Implement BeepQL parser | - | SQL-like syntax parser |
| 8 | 08 | Implement query executor | Task 7 | IQueryExecutor implementation |

---

## High Priority Tasks (38)

### Core Streaming (3)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 4 | Wire QuotaEnforcementService into producer interceptor chain | Phase 06 | R3-P5-04 G-5 gap |
| 10 | Add integration tests for coordinator lifecycle | - | Start/stop/dispose edge cases |
| 11 | Add integration tests for interceptor pipeline | - | Before/after ordering, mutation |

### Storage Layer (4)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 3 | Implement tier migration background service | Phase 10 | Segment age-based promotion |
| 4 | Add cold tier provider support (S3/Azure Blob) | Phase 03 | External blob storage integration |
| 8 | Implement blob object store for external providers | Task 4 | IBlobObjectStore implementations |
| 10 | Implement storage provider recovery on restart | - | Topic hydration from persisted state |

### Connectors (4)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 2 | Implement multi-partition sink fan-out | - | P7-01 G-3: partition 0 only |
| 4 | Add auto-restart from Failed state | - | P7-01 G-2: requires explicit RestartAsync |
| 5 | Wire connector metrics to StreamTelemetryInstrumentation | Phase 07 | P7-01 G-5: no OTel bridge |
| 13 | Add integration tests for source connector lifecycle | - | Deploy, poll, batch, error recovery |

### Sagas (2)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 4 | Add per-step timeout deadlines | - | P6-03 G-7: global only |
| 11 | Add integration tests for saga lifecycle | - | Start, handle events, complete |

### Scheduling (3)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 3 | Persist delivery status updates (Delivered/Failed) | - | R3-P5-04 G-4: memory-only |
| 4 | Write tombstone records for completed messages | Task 3 | Prevent WAL replay re-delivery |
| 5 | Add scheduler recovery integration tests | Task 2 | Restart and verify recovery |

### Rate Limiting (4)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 3 | Wire quota checks into topic creation path | Phase 01 | CheckTopicCreation enforcement |
| 4 | Wire quota checks into consumer group creation | Phase 01 | CheckConsumerGroupCreation |
| 5 | Implement token bucket rate limiter integration | - | IStreamRateLimiter in paths |
| 10 | Implement distributed rate limiting | Phase 09 | Cross-node coordination |

### Telemetry (5)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 2 | Wire publish latency histogram to producer path | Phase 01 | StreamTelemetryInstrumentation |
| 3 | Wire handler duration histogram to consumer path | Phase 01 | StreamTelemetryInstrumentation |
| 4 | Wire end-to-end latency histogram | Phase 01 | Producer to consumer latency |
| 5 | Wire connector metrics to OTel | Phase 03 | P7-01 G-5 |
| 9 | Implement consumer lag gauge registration | - | RegisterLagGauge with monitor |

### BeepQL (5)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 4 | Implement pull query execution | Task 3 | One-shot snapshot queries |
| 5 | Implement push query execution | Task 3 | Continuous streaming queries |
| 6 | Implement materialized view updates | Task 3 | Stream-to-view transformation |
| 12 | Add integration tests for pull queries | Task 4 | Snapshot query scenarios |
| 13 | Add integration tests for push queries | Task 5 | Continuous query scenarios |

### Configuration (3)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 3 | Implement Redis provider package | - | Beep.StreamingEvents.Redis |
| 4 | Implement SQL Server provider package | - | Beep.StreamingEvents.SqlServer |
| 5 | Implement PostgreSQL provider package | - | Beep.StreamingEvents.Postgres |

### Services (5)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 2 | Implement StorageBackupService | Phase 02 | Backup to external storage |
| 3 | Implement StorageRestoreService | Task 2 | Restore from backup |
| 4 | Implement TierMigrationService background loop | Phase 02 | Segment promotion |
| 13 | Add integration tests for retention enforcement | - | Retention policy application |
| 14 | Add integration tests for backup/restore | Task 2, Task 3 | Backup and restore scenarios |

---

## Medium Priority Tasks (43)

### Core Streaming (5)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 2 | Audit producer publish path | - | Schema validation permissive |
| 3 | Audit consumer consume path | - | Delegates to StreamConsumerRuntime |
| 5 | Implement schema registry compatibility enforcement | Phase 09 | Always returns compatible |
| 9 | Review subscription routing logic | - | Verify SubscriptionRoutingRules |
| 12 | Document interceptor extension points | - | Consumer plugin development |

### Storage Layer (4)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 1 | Audit FileBasedStorageProvider segment management | - | Segment rotation, index intervals |
| 2 | Review TieredReadRouter read path | - | Verify tier index consistency |
| 6 | Implement segment compression on migration | Task 3 | CompressOnMigrate config |
| 7 | Add migration verification | Task 6 | VerifyAfterMigration config |

### Connectors (6)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 3 | Implement TasksMax multi-task support | - | P7-01 G-4: config ignored |
| 6 | Add connector health webhook notifications | Phase 10 | Alert on degradation |
| 7 | Implement connector offset checkpoint persistence | Phase 02 | In-memory only |
| 8 | Add connector configuration validation | - | Validate required fields |
| 10 | Add Kafka source connector | - | Built-in Kafka integration |
| 11 | Add Kafka sink connector | - | Built-in Kafka integration |

### Sagas (4)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 6 | Add saga event replay for recovery | Task 2 | Rebuild from event log |
| 7 | Implement saga state snapshots | - | Periodic state snapshots |
| 9 | Add saga timeout alerting | Phase 10 | Webhook/email on timeout |
| 10 | Implement saga step retry with configurable policy | - | Per-step retry vs compensate |

### Scheduling (3)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 7 | Implement cron-based scheduling | - | Recurring scheduled messages |
| 8 | Add scheduled message priority support | - | High-priority first |
| 9 | Implement scheduler cluster coordination | Phase 01 | Avoid duplicate delivery |

### Rate Limiting (4)
| # | Task | Dependencies | Notes |
|---|---|---|---|
| 6 | Add per-tenant rate limit configuratio
