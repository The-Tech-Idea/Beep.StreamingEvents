# Phase 11 — Storage Management

**Goal**: Switch storage backends at runtime, migrate data between backends, and backup/restore
the platform state — fully cross-platform and storage-agnostic.

**Estimated effort**: 4 days  
**Prerequisite**: All storage provider modules (SQLite, LiteDB, SqlServer, PostgreSQL, Redis)
wired into DI via provider factories. Phase 0 config system complete.

---

## Command Tree

```
beep-stream storage status                         Current provider + connection info
beep-stream storage switch    <provider>  [options] Change storage backend (hot or with restart)
beep-stream storage migrate   --from <src>  --to <dest>  [options]  Copy data between backends
beep-stream storage verify    [<provider>]          Connection test + schema health
beep-stream storage init      [<provider>]          Create schema if not already present
beep-stream storage backup    --output <path>        Dump to portable archive
beep-stream storage restore   --input  <path>       Load from archive  [--confirm]
beep-stream storage list-providers                  All supported provider IDs + connection schemas
```

---

## Command Details

### `storage status`

```
Storage Provider: sqlite
  Connection    : Data Source=./beep-data/node.db
  Schema Ver    : 12
  Size          : 201 MB
  Tables/Keys   : 47
  Latency (ping): 1ms
  Status        : ✓ Healthy
```

With cluster mode, shows per-node storage if applicable.

### `storage switch <provider>`

Changes the active storage backend. Two modes:

**Hot switch** (`--hot`): Migrates all data to the new backend and atomically flips the provider
pointing, without stopping the node. Use only for online migrations.

**Restart switch** (default): Updates `beep-node.json`, prints a reminder to restart.

```
beep-stream storage switch postgres --host db --database beep --user beep --password secret
```

Output (restart mode):
```
✓ Storage provider configuration updated → postgres
  Config written to ~/.beep/beep-node.json
  ⚠ Restart required for changes to take effect.
  Run: beep-stream node restart
```

Output (hot mode):
```
Migrating data to [postgres]...
  ████████████████████░░░ 2041/2500   816 items/s  ETA: 00:00:01
✓ Migration complete — 2500 items transferred.
✓ Storage provider switched to postgres (live).
```

### `storage migrate --from <src> --to <dest>`

Copies all data from one backend to another without changing the active provider.

```
Options:
  --topics        <list>   Migrate only these topic streams (default: all)
  --batch-size    <n>      Items per batch (default: 500)
  --verify        After copying, verify record counts match
  --resume        Resume an interrupted migration using a checkpoint file
  --checkpoint    <file>   Path for checkpoint file (default: ./.beep-migrate-checkpoint.json)
```

Progress output:
```
Migration: sqlite → postgres   (2500 items)

  [1/6] ✓ Topics metadata
  [2/6] ✓ Consumer group offsets
  [3/6] ✓ Schema registry
  [4/6] ░ Stream messages                  1240/1500   827 items/s  ETA 00:00:00
  [5/6] ○ Saga states
  [6/6] ○ Outbox entries

✓ Migration completed.  Total: 2500 items.  Verification: ✓ counts match.
```

### `storage verify [<provider>]`

Tests connectivity and schema integrity for the given provider (default: current active provider).

Checks:
- Connection opens without error.
- All expected tables / key namespaces exist.
- Schema version matches expected version.
- Simple write/read/delete round-trip succeeds.

```
Verifying [postgres]...
  ✓ Connection opened (2ms)
  ✓ Schema version 12 (current)
  ✓ Tables present: 47/47
  ✓ Write/read/delete round-trip: OK (3ms)

✓ Verification passed.
```

### `storage init [<provider>]`

Creates all tables/indexes/collections for the specified provider.  
Idempotent — safe to run on an already-initialised database.

```
beep-stream storage init postgres

Initialising schema on [postgres]...
  ✓ topics table
  ✓ partitions table
  ✓ messages table
  ✓ consumer_offsets table
  ...
  ✓ 47 objects created (15 already existed — skipped)
```

### `storage backup --output <path>`

Dumps all storage to a portable gzip-compressed JSON-Lines archive.

Format: one JSON record per line, prefixed with an object-type header:
```json
{"type":"topic","data":{...}}
{"type":"message","data":{"topic":"orders.created","partition":0,"offset":0,"payload":"..."}}
{"type":"consumer_offset","data":{...}}
```

Manifest file included: `_manifest.json` with schema version, node ID, timestamp, and record counts.

```
beep-stream storage backup --output ./backup-2026-03-24.beep.gz

Backing up: sqlite → backup-2026-03-24.beep.gz
  Messages        :  1,204,033
  Topics          :          5
  Consumer offsets:        160
  Schemas         :          7
  Sagas           :         23
  Outbox entries  :          6

✓ Backup complete.  Size: 284 MB (compressed from 1.2 GB)
```

### `storage restore --input <path>`

Loads a backup archive. Restores to the currently active storage backend.

```
Options:
  --topics   <list>   Restore only specified topics
  --dry-run          Validate + count without writing
  --overwrite        If records already exist, replace them
```

Requires `--confirm` unless `--dry-run`.

Progress output: same 6-step format as `migrate`.

### `storage list-providers`

```
Supported Storage Providers
┌───────────────┬───────────────────┬────────────────────────────────────────────────────┐
│ Provider ID   │ NuGet Package     │ Required Connection Fields                         │
├───────────────┼───────────────────┼────────────────────────────────────────────────────┤
│ inmemory      │ (built-in)        │ none                                               │
│ sqlite        │ Microsoft.Data.Sqlite│ connectionString                               │
│ litedb        │ LiteDB            │ connectionString                                   │
│ sqlserver     │ Microsoft.Data.SqlClient│ connectionString                            │
│ postgres      │ Npgsql            │ host, database, username, password                 │
│ redis         │ StackExchange.Redis│ connectionString                                  │
└───────────────┴───────────────────┴────────────────────────────────────────────────────┘
```

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Commands/Storage/StorageStatusCommand.cs` | Current provider info |
| `Commands/Storage/StorageSwitchCommand.cs` | Hot/restart provider switch |
| `Commands/Storage/StorageMigrateCommand.cs` | Cross-backend migration |
| `Commands/Storage/StorageVerifyCommand.cs` | Connectivity + schema check |
| `Commands/Storage/StorageInitCommand.cs` | Schema creation |
| `Commands/Storage/StorageBackupCommand.cs` | Archive export |
| `Commands/Storage/StorageRestoreCommand.cs` | Archive import |
| `Commands/Storage/StorageListProvidersCommand.cs` | Provider capability table |
| `Services/StorageMigrationService.cs` | Batched cross-backend copy |
| `Services/StorageBackupService.cs` | gzip NDJSON export |
| `Services/StorageRestoreService.cs` | gzip NDJSON import |
| `Rendering/MigrationProgressRenderer.cs` | 6-step + item progress |

---

## Deliverables Checklist

- [ ] `Commands/Storage/` — 8 command classes
- [ ] `Services/StorageMigrationService.cs` — resume, checkpoint, verify
- [ ] `Services/StorageBackupService.cs` — gzip NDJSON with manifest
- [ ] `Services/StorageRestoreService.cs` — validate + optional dry-run
- [ ] `Rendering/MigrationProgressRenderer.cs`
- [ ] All 8 commands registered under `storage` branch

---

## Acceptance Criteria

1. `beep-stream storage status` shows provider name, connection, and ping.
2. `beep-stream storage verify postgres` passes if DB is reachable and schema is current.
3. `beep-stream storage init sqlite` completes idempotently with no errors.
4. `beep-stream storage backup --output test.beep.gz` creates a valid gzip file.
5. `beep-stream storage restore --input test.beep.gz --dry-run` counts records without writing.
6. `beep-stream storage migrate --from sqlite --to postgres --verify` succeeds with matching counts.
7. `beep-stream storage list-providers` shows all 6 providers in the capability table.
