# PostgreSQL Provider (Planned)

Durable relational provider leveraging PostgreSQL's JSONB, LISTEN/NOTIFY,
and advisory locks for efficient streaming infrastructure.

## Concern Coverage

| Concern | Class (planned) | Table | Notes |
|---------|-----------------|-------|-------|
| Idempotency store | `PostgresIdempotencyStore` | `beep.idempotency_claims` | `INSERT … ON CONFLICT DO NOTHING` — atomic claim |
| Dead letter writer | `PostgresDeadLetterWriter` | `beep.dead_letter_records` | JSONB payload, indexed by topic + time |
| Outbox store | `PostgresOutboxStore` | `beep.outbox_messages` | LISTEN/NOTIFY for push-based relay (no polling) |
| Checkpoint store | `PostgresCheckpointStore` | `beep.checkpoints` | `INSERT … ON CONFLICT DO UPDATE` (upsert) |
| Saga state store | `PostgresSagaStateStore` | `beep.saga_states` | JSONB + `xmin` for optimistic concurrency |
| Distributed lock | `PostgresDistributedLock` | — (advisory locks) | `pg_advisory_lock` / `pg_try_advisory_lock` |

## Implementation Roadmap

### Phase A — Schema bootstrap + idempotency
1. Add `Npgsql` package reference.
2. Create `PostgresSchemaBootstrapper` — auto-creates `beep` schema and tables.
3. Implement `PostgresIdempotencyStore : IIdempotencyStore`.
   - `TryClaimAsync` → `INSERT INTO beep.idempotency_claims … ON CONFLICT DO NOTHING` + check affected rows.
   - Expired-claim cleanup via background task or `DELETE WHERE expires_at < now()`.
4. Register `"postgres"` in `BeepStreaming.ResolveProviders`.

### Phase B — Outbox + checkpoint
5. `PostgresOutboxStore` — INSERT in transaction, LISTEN/NOTIFY for relay trigger.
6. `PostgresCheckpointStore` — upsert with `ON CONFLICT DO UPDATE`.
7. Integration tests against Docker PostgreSQL (Testcontainers).

### Phase C — DLQ + saga + advisory locks
8. `PostgresDeadLetterWriter` — JSONB storage with GIN index on payload.
9. `PostgresSagaStateStore` — JSONB column + `xmin` system column for OCC.
10. `PostgresDistributedLock` — `pg_try_advisory_lock(bigint)` with hashed resource name.

## Table Schemas

```sql
CREATE SCHEMA IF NOT EXISTS beep;

CREATE TABLE beep.idempotency_claims (
    idempotency_key TEXT        PRIMARY KEY,
    claimed_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    expires_at      TIMESTAMPTZ NOT NULL,
    status          TEXT        NOT NULL DEFAULT 'Claimed'
);
CREATE INDEX ix_idem_expiry ON beep.idempotency_claims(expires_at);

CREATE TABLE beep.outbox_messages (
    id              BIGSERIAL   PRIMARY KEY,
    topic           TEXT        NOT NULL,
    partition_key   TEXT,
    payload         JSONB       NOT NULL,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    dispatched_at   TIMESTAMPTZ
);
CREATE INDEX ix_outbox_pending ON beep.outbox_messages(dispatched_at) WHERE dispatched_at IS NULL;

-- Trigger for LISTEN/NOTIFY push relay
CREATE OR REPLACE FUNCTION beep.notify_outbox() RETURNS trigger AS $$
BEGIN
    PERFORM pg_notify('beep_outbox', NEW.id::text);
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER trg_outbox_notify
    AFTER INSERT ON beep.outbox_messages
    FOR EACH ROW EXECUTE FUNCTION beep.notify_outbox();

CREATE TABLE beep.checkpoints (
    consumer_group  TEXT    NOT NULL,
    partition_id    INT     NOT NULL,
    "offset"        BIGINT  NOT NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (consumer_group, partition_id)
);

CREATE TABLE beep.dead_letter_records (
    id              BIGSERIAL   PRIMARY KEY,
    topic           TEXT        NOT NULL,
    event_id        TEXT,
    payload         JSONB       NOT NULL,
    reason          TEXT,
    failed_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
    replayed_at     TIMESTAMPTZ
);
CREATE INDEX ix_dlq_topic_time ON beep.dead_letter_records(topic, failed_at);

CREATE TABLE beep.saga_states (
    saga_id         TEXT    PRIMARY KEY,
    saga_type       TEXT    NOT NULL,
    state_json      JSONB   NOT NULL,
    status          TEXT    NOT NULL DEFAULT 'Active',
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now()
    -- Use xmin system column for optimistic concurrency
);
```

## Operational Prerequisites

- **PostgreSQL 14+** (for improved JSON and performance features).
- **Extensions**: none required; `pg_trgm` optional for text search on DLQ.
- **Retention cleanup**: scheduled `DELETE` or `pg_cron` for expired claims and dispatched outbox rows.
- **Advisory lock scope**: session-level by default; use `pg_try_advisory_xact_lock` for transaction-scoped.
- **Connection pooling**: Npgsql built-in pooling or PgBouncer (transaction mode).
- **Monitoring**: track `beep.outbox_messages` pending count, advisory lock contention, table bloat via `pg_stat_user_tables`.

## Config Keys

```properties
postgres.connection.string=Host=localhost;Database=beep_streaming;Username=beep;Password=secret
postgres.schema=beep
postgres.auto.create.schema=true
postgres.command.timeout=30s
postgres.cleanup.interval=5m
postgres.cleanup.batch.size=1000
postgres.use.listen.notify=true
```

## NuGet Package

- `Npgsql` (latest stable)

## PostgreSQL Advantages over SQL Server

- **LISTEN/NOTIFY** eliminates outbox polling — push-based relay.
- **Advisory locks** — no table needed for distributed locking.
- **JSONB** with GIN indexes — efficient DLQ and saga state queries.
- **`ON CONFLICT`** — cleaner upsert syntax for checkpoints and claims.

## Status

**Not yet implemented.** Roadmap defined in enhancement plan Phase 06.
