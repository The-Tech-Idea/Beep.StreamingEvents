# Phase 7 — Schema Registry

**Goal**: Register, version, and validate message schemas (JSON Schema, Avro, Protobuf).
Producers can enforce schema compatibility. Consumers can look up the schema for a topic.

**Estimated effort**: 3 days  
**Prerequisite**: Phase 2 (topics). `ISchemaRegistry` (interface from Beep.StreamingEvents)
and `RedisSchemaRegistry` / `SqliteSchemaRegistry` implementations must exist.

---

## Command Tree

```
beep-stream schema list    [--topic <name>]          All registered schemas (optionally by topic)
beep-stream schema get     <subject> [--version <n>]  Show schema by subject + version
beep-stream schema register <subject> --file <path> [--type json|avro|proto]
beep-stream schema validate <subject> --file <payload>  Check payload against schema
beep-stream schema compat   <subject> --file <path>   Check new schema compatibility before registering
beep-stream schema versions <subject>                 Version history for a subject
beep-stream schema delete   <subject> [--version <n>] [--confirm]
beep-stream schema export   [--output <file>]          Export all schemas as zip bundle
beep-stream schema import   <bundle.zip>               Import schema bundle
```

REPL: `schema list`, `schema get <subject>`, etc.

---

## Command Details

### `schema list`

```
Schema Registry  (7 schemas)

┌─────────────────────────────────┬───────────┬─────────┬──────────────────────┬───────────────────────┐
│ Subject                         │ Type      │ Latest  │ Compatibility        │ Updated               │
├─────────────────────────────────┼───────────┼─────────┼──────────────────────┼───────────────────────┤
│ orders.created-value            │ JSON      │    3    │ BACKWARD             │ 2026-03-24 10:00 UTC  │
│ payments.processed-value        │ JSON      │    1    │ FULL                 │ 2026-03-23 09:00 UTC  │
│ order-key                       │ JSON      │    1    │ BACKWARD             │ 2026-03-22 08:00 UTC  │
│ inventory.event-value           │ Avro      │    2    │ BACKWARD             │ 2026-03-21 07:00 UTC  │
│ user.profile-value              │ Protobuf  │    1    │ BACKWARD             │ 2026-03-20 06:00 UTC  │
└─────────────────────────────────┴───────────┴─────────┴──────────────────────┴───────────────────────┘
```

### `schema get <subject>`

Renders the schema with syntax highlighting.

```
Subject  : orders.created-value
Type     : JSON Schema
Version  : 3
Schema ID: 17

{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "type": "object",
  "required": ["orderId", "amount", "currency"],
  "properties": {
    "orderId":   { "type": "string" },
    "amount":    { "type": "number", "minimum": 0 },
    "currency":  { "type": "string", "enum": ["USD", "EUR", "GBP"] },
    "timestamp": { "type": "string", "format": "date-time" }
  }
}
```

With `--version 2` returns the previous version.

### `schema register <subject>`

```
--file     <path>          Path to schema file
--type     json|avro|proto  Schema type (auto-detected from extension if omitted)
--compat   BACKWARD|FORWARD|FULL|NONE   Override compatibility level for this subject
```

Validates schema syntax before registering.  
If a previous version exists, runs compatibility check first (same as `schema compat`).

Output:
```
✓ Schema registered
  Subject   : orders.created-value
  Version   : 4
  Schema ID : 22
  Compat    : BACKWARD (passed)
```

### `schema validate <subject>`

```
beep-stream schema validate orders.created-value --file ./payload.json
```

Reads the latest schema for the subject and validates the payload file.

```
✓ Payload is valid against [orders.created-value] (version 3)
```

Failed:
```
✗ Validation failed:
  [1] $.currency: value "BTC" is not in enum ["USD", "EUR", "GBP"]
  [2] $.amount: expected number, got string
```

### `schema compat <subject>`

Checks whether a proposed new schema would pass compatibility rules without registering it.

```
✓ Compatible (BACKWARD)
  New fields with defaults:  2  (allowed)
  Removed fields:            0
  Renamed fields:            0
```

```
✗ Incompatible (BACKWARD)
  Removed required fields:  "orderId"  ← required by consumers running old schema
  Type changed:             "amount" string → number  ← BREAKING
```

### `schema versions <subject>`

```
Version history: orders.created-value
┌─────────┬─────────────┬──────────────────────┬──────────────────────┐
│ Version │ Schema ID   │ Compatible With      │ Registered           │
├─────────┼─────────────┼──────────────────────┼──────────────────────┤
│    1    │     10      │ —                    │ 2026-03-22 10:00 UTC │
│    2    │     14      │ v1 (BACKWARD ✓)      │ 2026-03-23 10:00 UTC │
│    3    │     17      │ v2 (BACKWARD ✓)      │ 2026-03-24 10:00 UTC │
└─────────┴─────────────┴──────────────────────┴──────────────────────┘
```

### `schema delete <subject>`

With `--version n`: soft-delete a specific version (`isDeleted=true` in the registry).  
Without `--version`: deletes the entire subject (all versions).  
Requires `--confirm`.

### `schema export / import`

Export builds a ZIP archive: `schema_export_<timestamp>.zip` containing:
- One file per schema: `<subject>-v<n>.<ext>` (`.json`, `.avsc`, `.proto`)
- A `manifest.json` with subject metadata

Import validates all schemas before registering.

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Commands/Schema/SchemaListCommand.cs` | All subjects table |
| `Commands/Schema/SchemaGetCommand.cs` | Syntax-highlighted schema display |
| `Commands/Schema/SchemaRegisterCommand.cs` | Parse + compat-check + register |
| `Commands/Schema/SchemaValidateCommand.cs` | Validate payload against schema |
| `Commands/Schema/SchemaCompatCommand.cs` | Dry-run compat check |
| `Commands/Schema/SchemaVersionsCommand.cs` | Version history table |
| `Commands/Schema/SchemaDeleteCommand.cs` | Soft-delete subject / version |
| `Commands/Schema/SchemaExportCommand.cs` | ZIP bundle export |
| `Commands/Schema/SchemaImportCommand.cs` | ZIP bundle import |
| `Services/SchemaCompatibilityChecker.cs` | BACKWARD/FORWARD/FULL logic |
| `Services/SchemaValidator.cs` | JSON Schema / Avro / Proto validation |
| `Rendering/SchemaRenderer.cs` | Syntax-highlighted JSON/Avro/Proto display |

---

## Schema Type Support

| Type | Extension | Syntax Highlight | Validation Library |
|---|---|---|---|
| JSON Schema | `.json` | Spectre JSON markup | `JsonSchema.Net` |
| Avro | `.avsc` | Spectre JSON markup | `Apache.Avro` |
| Protobuf | `.proto` | Plain text (no highlight) | `Google.Protobuf.Reflection` |

---

## Deliverables Checklist

- [ ] `Commands/Schema/` — 9 command classes
- [ ] `Services/SchemaCompatibilityChecker.cs` — BACKWARD/FORWARD/FULL/NONE
- [ ] `Services/SchemaValidator.cs` — JSON Schema validation against `JsonSchema.Net`
- [ ] `Rendering/SchemaRenderer.cs` — syntax-highlighted display
- [ ] `JsonSchema.Net` package added to csproj
- [ ] `YamlDotNet` (already from Phase 2) — used for Avro `.avsc` display
- [ ] All 9 commands registered under `schema` branch

---

## Acceptance Criteria

1. `beep-stream schema register orders.created-value --file schema.json` registers version 1.
2. `beep-stream schema get orders.created-value` shows syntax-highlighted JSON Schema.
3. `beep-stream schema validate orders.created-value --file valid.json` exits 0.
4. `beep-stream schema validate orders.created-value --file invalid.json` exits 1 with error list.
5. `beep-stream schema compat orders.created-value --file breaking.json` exits 1 and shows what broke.
6. `beep-stream schema versions orders.created-value` shows version history table.
7. `beep-stream schema export | beep-stream schema import` (via file) round-trips without error.
