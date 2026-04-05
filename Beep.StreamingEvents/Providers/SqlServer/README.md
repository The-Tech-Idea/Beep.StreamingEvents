# SQL Server Provider (Planned)

Durable relational provider for transactional workloads requiring
ACID guarantees, point-in-time recovery, and enterprise operational tooling.

## Concern Coverage

| Concern | Class (planned) | Table | Notes |
|---------|-----------------|-------|-------|
| Idempotency store | `SqlServerIdempotencyStore` | `beep.IdempotencyClaims` | INSERT with unique index — atomic claim |
| Dead letter writer | `SqlServerDeadLetterWriter` | `beep.DeadLetterRecords` | Indexed by topic + timestamp |
| Outbox store | `SqlServerOutboxStore` | `beep.OutboxMessages` | Polled relay with `DispatchedAt IS NULL` |
| Checkpoint store | `SqlServerCheckpointStore` | `beep.Checkpoints` | Upsert per group + partition |
| Saga state store | `SqlServerSagaStateStore` | `beep.SagaStates` | JSON payload + version column for optimistic concurrency |

## Implementation Roadmap

### Phase A — Schema bootstrap + idempotency
1. Add `Microsoft.Data.SqlClient` package reference.
2. Create `SqlServerSchemaBootstrapper` — auto-creates `beep` schema and tables on first use.
3. Implement `SqlServerIdempotencyStore : IIdempotencyStore`.
   - `TryClaimAsync` → `INSERT … IF NOT EXISTS` (or `MERGE`) with expiry column.
   - Background cleanup: `DELETE WHERE ExpiresAt < GETUTCDATE()`.
4. Register `"sqlserver"` in `BeepStreaming.ResolveProviders`.

### Phase B — Outbox + checkpoint
5. `SqlServerOutboxStore` — transactional INSERT, background relay polling.
6. `SqlServerCheckpointStore` — `MERGE` (upsert) per group:partition.
7. Integration tests against localdb or Docker SQL Server.

### Phase C — DLQ + saga
8. `SqlServerDeadLetterWriter` — INSERT + indexed query by topic/time.
9. `SqlServerSagaStateStore` — JSON column + `RowVersion` for optimistic concurrency.

## Table Schemas

```sql
CREATE SCHEMA beep;

CREATE TABLE beep.IdempotencyClaims (
    IdempotencyKey  NVARCHAR(512) NOT NULL PRIMARY KEY,
    ClaimedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    ExpiresAt       DATETIME2     NOT NULL,
    Status          NVARCHAR(20)  NOT NULL DEFAULT 'Claimed'
);
CREATE INDEX IX_IdempotencyClaims_Expiry ON beep.IdempotencyClaims(ExpiresAt);

CREATE TABLE beep.OutboxMessages (
    Id              BIGINT IDENTITY PRIMARY KEY,
    Topic           NVARCHAR(256) NOT NULL,
    PartitionKey    NVARCHAR(256),
    Payload         NVARCHAR(MAX) NOT NULL,
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    DispatchedAt    DATETIME2     NULL
);
CREATE INDEX IX_Outbox_Pending ON beep.OutboxMessages(DispatchedAt) WHERE DispatchedAt IS NULL;

CREATE TABLE beep.Checkpoints (
    ConsumerGroup   NVARCHAR(256) NOT NULL,
    PartitionId     INT           NOT NULL,
    Offset          BIGINT        NOT NULL,
    UpdatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    PRIMARY KEY (ConsumerGroup, PartitionId)
);

CREATE TABLE beep.DeadLetterRecords (
    Id              BIGINT IDENTITY PRIMARY KEY,
    Topic           NVARCHAR(256) NOT NULL,
    EventId         NVARCHAR(256),
    Payload         NVARCHAR(MAX) NOT NULL,
    Reason          NVARCHAR(1000),
    FailedAt        DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    ReplayedAt      DATETIME2     NULL
);
CREATE INDEX IX_DLQ_Topic_Time ON beep.DeadLetterRecords(Topic, FailedAt);

CREATE TABLE beep.SagaStates (
    SagaId          NVARCHAR(256) NOT NULL PRIMARY KEY,
    SagaType        NVARCHAR(256) NOT NULL,
    StateJson       NVARCHAR(MAX) NOT NULL,
    Status          NVARCHAR(20)  NOT NULL DEFAULT 'Active',
    RowVersion      ROWVERSION,
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);
```

## Operational Prerequisites

- **SQL Server 2019+** or **Azure SQL Database** (S1+ tier recommended).
- **Retention cleanup**: scheduled job or background task to DELETE expired idempotency claims and dispatched outbox rows.
- **Index maintenance**: rebuild indexes on `OutboxMessages` and `DeadLetterRecords` periodically.
- **Connection pooling**: use `Microsoft.Data.SqlClient` built-in pooling (default enabled).
- **Monitoring**: track `beep.OutboxMessages` pending count, DLQ growth rate, idempotency table size.

## Config Keys

```properties
sqlserver.connection.string=Server=localhost;Database=BeepStreaming;Trusted_Connection=true;TrustServerCertificate=true
sqlserver.schema=beep
sqlserver.auto.create.schema=true
sqlserver.command.timeout=30s
sqlserver.cleanup.interval=5m
sqlserver.cleanup.batch.size=1000
```

## NuGet Package

- `Microsoft.Data.SqlClient` (latest stable)

## Status

**Not yet implemented.** Roadmap defined in enhancement plan Phase 06.
