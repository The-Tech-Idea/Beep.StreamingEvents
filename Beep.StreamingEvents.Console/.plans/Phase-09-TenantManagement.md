# Phase 9 — Tenant Management

**Goal**: Register, suspend, activate, and retire tenants in a multi-tenant streaming deployment.
Each tenant gets isolated stream namespaces. The CLI exposes the full tenant lifecycle plus
a live event tail scoped to a tenant.

**Estimated effort**: 3 days  
**Prerequisite**: Phase 2 (topics) and `ITenantStreamRegistry` available in DI.

---

## Command Tree

```
beep-stream tenant list                              All tenants
beep-stream tenant describe  <tenantId>              Details + assigned streams
beep-stream tenant register  <tenantId>  [options]   Onboard new tenant
beep-stream tenant suspend   <tenantId>  [--reason <text>]  [--confirm]
beep-stream tenant activate  <tenantId>              Re-activate a suspended tenant
beep-stream tenant retire    <tenantId>  [--confirm]  Permanently decommission
beep-stream tenant streams   <tenantId>              Assigned stream namespaces
beep-stream tenant events    <tenantId>  [--tail]    Lifecycle event log
```

REPL aliases: `tenant list`, `tenant describe <id>`, etc.

---

## Command Details

### `tenant list`

```
Tenants (5)

┌──────────────────┬────────────────────────────┬────────────┬──────────┬──────────────────────┐
│ Tenant ID        │ Name                       │ Status     │ Streams  │ Registered           │
├──────────────────┼────────────────────────────┼────────────┼──────────┼──────────────────────┤
│ tenant-acme      │ Acme Corp                  │ ● Active   │    8     │ 2026-01-15 09:00 UTC │
│ tenant-globex    │ Globex Inc                 │ ● Active   │    5     │ 2026-02-01 10:00 UTC │
│ tenant-initech   │ Initech                    │ ⏸ Suspended│    3     │ 2026-02-15 11:00 UTC │
│ tenant-duff      │ Duff Beer Co               │ ● Active   │    2     │ 2026-03-01 08:00 UTC │
│ tenant-staple    │ Staple & Sons              │ 🗑 Retired  │    0     │ 2025-12-01 07:00 UTC │
└──────────────────┴────────────────────────────┴────────────┴──────────┴──────────────────────┘
```

### `tenant describe <tenantId>`

```
Tenant: tenant-acme
  Name         : Acme Corp
  Status       : ● Active
  Tier         : Standard
  Created      : 2026-01-15 09:00 UTC
  Last Activity: 2026-03-24 13:41 UTC

Assigned Streams (8)
┌──────────────────────────────────┬────────────┬─────────────┬──────────────────────┐
│ Stream Name                      │ Partitions │ Retention   │ Messages (24h)       │
├──────────────────────────────────┼────────────┼─────────────┼──────────────────────┤
│ acme/orders.created              │     4      │ 7 days      │         8,204        │
│ acme/payments.processed          │     2      │ 7 days      │         8,188        │
│ acme/notifications.sent          │     1      │ 1 day       │        12,043        │
│ acme/inventory.updated           │     2      │ 3 days      │         1,902        │
│ acme/dead.letters                │     1      │ 30 days     │             3        │
└──────────────────────────────────┴────────────┴─────────────┴──────────────────────┘
```

### `tenant register <tenantId>`

```
Options:
  --name        <displayName>
  --tier        Free|Standard|Premium  (default: Standard)
  --streams     <file.yaml>            Pre-seed topic definitions
  --config      "k=v,k2=v2"           Arbitrary tenant-level config
```

Creates the tenant in `ITenantStreamRegistry`, provisions the default stream namespace
`<tenantId>/`, and applies any seed topics from `--streams`.

Output:
```
✓ Tenant [tenant-newco] registered
  Name      : NewCo Ltd
  Tier      : Standard
  Namespace : newco/
  Streams   : 0 (use `tenant streams newco` to add)
```

### `tenant suspend <tenantId>`

Marks status as `Suspended`. All inbound produce operations for the tenant's namespace
are rejected with `429 Tenant Suspended`.

```
Options:
  --reason <text>   Human-readable suspension reason stored in audit log
```

Output:
```
⏸ Tenant [tenant-initech] suspended
  Reason : Non-payment — invoice #INV-0042 overdue
```

### `tenant activate <tenantId>`

Clears `Suspended` flag, re-enables produce/consume for that namespace.

### `tenant retire <tenantId>`

Permanently decommissions the tenant:
1. Moves status to `Retiring`.
2. Drains all active consumer groups.
3. Archives stream data to a configurable archive topic / bucket (if configured).
4. Deletes all streams in the tenant's namespace.
5. Removes tenant from registry.

Requires `--confirm`. Shows a numbered step progress list.

```
Retiring tenant [tenant-staple]...
  [1/5] ✓ Suspending active consumers
  [2/5] ✓ Draining consumer groups (0 remaining)
  [3/5] ✓ Archiving stream data (archive-enabled: false, skipping)
  [4/5] ✓ Deleting streams in namespace staple/
  [5/5] ✓ Removing tenant registration

✓ Tenant [tenant-staple] retired.
```

### `tenant streams <tenantId>`

Shows the stream namespace for the tenant:

```
beep-stream tenant streams tenant-acme
```

Same as the streams section of `tenant describe`, but available as standalone command (pipeline-friendly).  
With `--format json`:
```json
[
  { "stream": "acme/orders.created", "partitions": 4, "retentionMs": 604800000 }
]
```

### `tenant events <tenantId> [--tail]`

Lifecycle event log for the tenant:

```
Lifecycle Events: tenant-acme

┌──────────────────────────────────────────────────────────────────────────────────────┐
│ 2026-01-15 09:00 UTC  Registered         (by admin@acme.corp)                        │
│ 2026-01-16 10:00 UTC  StreamAdded        acme/orders.created                         │
│ 2026-02-10 15:00 UTC  StreamAdded        acme/payments.processed                     │
│ 2026-03-01 09:00 UTC  TierUpgraded       Free → Standard                             │
│ 2026-03-24 13:41 UTC  ConsumerConnected  group=acme-payment-processor                │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

With `--tail`: keeps watching and appends new events as they arrive.

---

## Namespace Isolation Rules

`ITenantStreamRegistry` enforces these conventions:

| Concept | Convention |
|---|---|
| Stream namespace | `<tenantId>/` prefix on all topic names |
| Consumer group prefix | `<tenantId>-` |
| DLQ namespace | `<tenantId>/dead.letters` |
| Schema subject prefix | `<tenantId>/<subject>-value` |

Cross-tenant queries are blocked at the API level — each operation validates that the caller's
tenant scope matches the requested resource prefix.

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Commands/Tenant/TenantListCommand.cs` | All tenants table |
| `Commands/Tenant/TenantDescribeCommand.cs` | Detail + streams panel |
| `Commands/Tenant/TenantRegisterCommand.cs` | Onboard + seed topics |
| `Commands/Tenant/TenantSuspendCommand.cs` | Suspend with reason |
| `Commands/Tenant/TenantActivateCommand.cs` | Re-activate |
| `Commands/Tenant/TenantRetireCommand.cs` | Multi-step decommission |
| `Commands/Tenant/TenantStreamsCommand.cs` | Stream list for one tenant |
| `Commands/Tenant/TenantEventsCommand.cs` | Lifecycle event log + tail |
| `Rendering/TenantStatusRenderer.cs` | Status icons + colouring |
| `Rendering/TenantRetireProgressRenderer.cs` | 5-step decommission progress |
| `Services/TenantLifecycleService.cs` | Orchestrate retire steps |

---

## Deliverables Checklist

- [ ] `Commands/Tenant/` — 8 command classes
- [ ] `Services/TenantLifecycleService.cs` — retire orchestration
- [ ] `Rendering/TenantStatusRenderer.cs`
- [ ] `Rendering/TenantRetireProgressRenderer.cs`
- [ ] All 8 commands registered under `tenant` branch

---

## Acceptance Criteria

1. `beep-stream tenant register tenant-test --name "Test Co"` creates the tenant and namespace.
2. `beep-stream tenant list` shows the new tenant as `Active`.
3. `beep-stream tenant suspend tenant-test --reason "test suspension"` sets status to `Suspended`.
4. Produce to `test/anything` while suspended returns an appropriate error.
5. `beep-stream tenant activate tenant-test` restores `Active` status.
6. `beep-stream tenant retire tenant-test --confirm` runs all 5 steps and exits 0.
7. `beep-stream tenant events tenant-test --tail` streams lifecycle events; Ctrl-C exits cleanly.
