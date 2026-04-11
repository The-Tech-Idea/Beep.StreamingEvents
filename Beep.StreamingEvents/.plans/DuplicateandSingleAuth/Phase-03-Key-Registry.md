# Phase 03 — Key Registry Unification

**Status:** Pending  
**Prerequisites:** Phase 02 complete  
**Risk:** Medium — affects `ToJson()`, `ToNodeConfigRecord()`, `FromNodeConfigRecord()`, and `KnownBindings` host binding; full config regression test run required

---

## Objective

Eliminate the three independently maintained key sets (`JsonFriendlyKeys`, `NodeRecordStructuredKeys`, `KnownBindings`) by generating them from a single authoritative source of truth in `BeepStreamConfigFile.Keys.cs`. Adding a new canonical config key must require only one edit, enforced by a consistency test.

---

## In scope

- New partial `BeepStreamConfigFile.Keys.cs` with the master `AllKeys` array
- Derived `JsonFriendlyKeys` and `NodeRecordStructuredKeys` as computed collections
- `BeepStreamHostConfiguration.KnownBindings` generated from `AllKeys`
- Integration test `KeyRegistry_CoreKeySetConsistency`

## Out of scope

- Changes to config parsing/serialization logic beyond reading from the new derived sets
- Changes to the canonical key strings themselves (no renames)

---

## Target files

| Path | Change type | Risk |
|------|------------|------|
| `Beep.StreamingEvents/BeepStreamConfigFile.Keys.cs` | New file | M |
| `Beep.StreamingEvents/BeepStreamConfigFile.Json.cs` | Refactor — replace `JsonFriendlyKeys` and `NodeRecordStructuredKeys` literals | M |
| `Beep.StreamingEvents/BeepStreamHostConfiguration.cs` | Refactor — derive `KnownBindings` from `AllKeys` | M |
| `Beep.StreamingEvents.Tests/…/KeyRegistryTests.cs` | New test file | L |

---

## Design decision: Option A (recommended)

Create `BeepStreamConfigFile.Keys.cs` as a partial of `BeepStreamConfigFile`. `BeepStreamHostConfiguration` reads the internal `AllKeys` to generate its `KnownBindings`.

**Coupling:** `BeepStreamHostConfiguration` already depends on `BeepStreamConfigFile` indirectly. Making this explicit is acceptable.

---

## New file: `BeepStreamConfigFile.Keys.cs`

```csharp
using System.Collections.Frozen;

namespace TheTechIdea.Beep.StreamandEvents;

public sealed partial class BeepStreamConfigFile
{
    private sealed record ConfigKeyDef(
        string Canonical,
        string[] HostAliases,
        bool IsJsonFriendly,
        bool IsNodeRecordStructured);

    internal static readonly ConfigKeyDef[] AllKeys =
    [
        new("node.id",                     ["nodeId", "node:id", "NODE_ID"],                                         true,  true),
        new("node.endpoint",               ["endpoint", "node:endpoint", "NODE_ENDPOINT"],                           true,  true),
        new("node.display.name",           ["displayName", "node:displayName"],                                      true,  false),
        new("node.role",                   ["role", "node:role", "NODE_ROLE"],                                       true,  true),
        new("node.metrics.port",           ["metricsPort", "metrics:port", "METRICS_PORT"],                         true,  true),
        new("node.region",                 ["region", "node:region", "NODE_REGION"],                                 true,  true),
        new("node.datacenter",             ["datacenter", "node:datacenter", "NODE_DATACENTER"],                     true,  false),
        new("node.rack",                   ["rack", "node:rack", "NODE_RACK"],                                       true,  false),
        new("storage.provider",            ["storageProvider", "storage:provider", "STORAGE_PROVIDER"],              true,  true),
        new("storage.connection",          ["storageConnection", "storage:connection", "STORAGE_CONNECTION"],        true,  true),
        new("storage.path",                ["storagePath", "storage:path", "STORAGE_PATH"],                         true,  true),
        new("checkpoint.provider",         ["checkpointProvider", "checkpoint:provider"],                            false, false),
        new("checkpoint.connection",       ["checkpointConnection", "checkpoint:connection"],                        false, false),
        new("idempotency.provider",        ["idempotencyProvider", "idempotency:provider"],                          false, false),
        new("deadletter.provider",         ["deadLetterProvider", "deadletter:provider"],                            false, false),
        new("outbox.provider",             ["outboxProvider", "outbox:provider"],                                    false, false),
        new("schema.registry.provider",    ["schemaRegistryProvider", "schema:registry:provider"],                   false, false),
        new("cluster.id",                  ["clusterId", "cluster:id", "CLUSTER_ID"],                               true,  true),
        new("cluster.seeds",               ["clusterSeeds", "cluster:seeds", "CLUSTER_SEEDS"],                       true,  true),
        new("cluster.replication.factor",  ["replicationFactor", "cluster:replicationFactor"],                       true,  true),
        new("cluster.min.isr",             ["minInSyncReplicas", "cluster:minISR"],                                  true,  false),
        new("tier.enabled",                ["tierEnabled", "tier:enabled", "TIER_ENABLED"],                         false, false),
        new("tier.provider",               ["tierProvider", "tier:provider", "TIER_PROVIDER"],                       false, false),
        new("tier.connection",             ["tierConnection", "tier:connection"],                                     false, false),
        new("tier.container",              ["tierContainer", "tier:container"],                                       false, false),
        new("tier.threshold.bytes",        ["tierThresholdBytes", "tier:thresholdBytes"],                            false, false),
        new("http.health.enabled",         ["healthEnabled", "http:health:enabled"],                                 true,  false),
        new("http.admin.enabled",          ["adminEnabled", "http:admin:enabled"],                                   true,  false),
        new("http.admin.port",             ["adminPort", "http:admin:port", "ADMIN_PORT"],                           true,  false),
        new("http.metrics.enabled",        ["metricsEnabled", "http:metrics:enabled"],                               true,  false),
        new("security.oidc.authority",     ["oidcAuthority", "security:oidc:authority", "OIDC_AUTHORITY"],           true,  false),
        new("security.oidc.clientid",      ["oidcClientId", "security:oidc:clientId", "OIDC_CLIENT_ID"],             true,  false),
        new("security.oidc.audience",      ["oidcAudience", "security:oidc:audience", "OIDC_AUDIENCE"],              true,  false),
        new("security.require.auth",       ["requireAuth", "security:requireAuth"],                                   true,  false),
        new("config.version",              ["configVersion", "config:version"],                                       true,  false),
    ];

    private static readonly FrozenSet<string> _jsonFriendlyKeys =
        AllKeys.Where(k => k.IsJsonFriendly)
               .Select(k => k.Canonical)
               .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> _nodeRecordStructuredKeys =
        AllKeys.Where(k => k.IsNodeRecordStructured)
               .Select(k => k.Canonical)
               .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    // The existing field references in Json.cs are updated to use these computed sets.
    private static IReadOnlySet<string> JsonFriendlyKeys        => _jsonFriendlyKeys;
    private static IReadOnlySet<string> NodeRecordStructuredKeys => _nodeRecordStructuredKeys;
}
```

---

## `BeepStreamHostConfiguration` update

Replace the hand-written `KnownBindings` list with a computed property:

```csharp
public static IReadOnlyList<BeepStreamHostBinding> KnownBindings { get; } =
    BeepStreamConfigFile.AllKeys
        .Select(k => new BeepStreamHostBinding(k.Canonical, k.HostAliases))
        .ToList()
        .AsReadOnly();
```

Confirm that `BeepStreamHostBinding` constructor signature matches `(string canonical, string[] aliases)`.

---

## Implementation checklist

- [ ] Audit existing `JsonFriendlyKeys` (17 entries) and `NodeRecordStructuredKeys` (15 entries) — map every key to a `ConfigKeyDef` row with correct `IsJsonFriendly`/`IsNodeRecordStructured` flags
- [ ] Audit existing `KnownBindings` (35 records) — map every canonical key and its aliases to the same `ConfigKeyDef` rows
- [ ] Identify any keys present in `KnownBindings` but absent in `JsonFriendlyKeys`/`NodeRecordStructuredKeys` (or vice versa) — document in Phase-03 doc as "previously undocumented drift"
- [ ] Create `Beep.StreamingEvents/BeepStreamConfigFile.Keys.cs` with complete `AllKeys` array
- [ ] Update `BeepStreamConfigFile.Json.cs`: remove the two `HashSet<string>` field initialisers; point to `_jsonFriendlyKeys` / `_nodeRecordStructuredKeys` from the new partial
- [ ] Update `BeepStreamHostConfiguration.cs`: replace `KnownBindings` body with computed version from `AllKeys`
- [ ] Confirm `ToJson()`, `ToNodeConfigRecord()`, `FromNodeConfigRecord()` all produce byte-for-byte identical output (before/after round-trip test)
- [ ] Write `KeyRegistryTests.cs`:
  - `AllKeys_ContainsNoCanonicalDuplicates`
  - `JsonFriendlyKeys_IsSubsetOfAllKeys`
  - `NodeRecordStructuredKeys_IsSubsetOfAllKeys`
  - `KnownBindings_CanonicalKeysMatchAllKeysCanonicals`
  - `KnownBindings_AliasCountMatchesAllKeys`
- [ ] `dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj` — zero errors
- [ ] `dotnet test --filter "FullyQualifiedName~ConfigurationCentralizationRegressionTest"` — all green
- [ ] `dotnet test --filter "KeyRegistry"` — all green

---

## Intentional behavior changes

None. The sets are reordered (now sorted by definition order in `AllKeys`) but `ToJson()` and `FromNodeConfigRecord()` use `HashSet<string>` membership checks, not ordered enumeration.

---

## Verification

```bash
dotnet build Beep.StreamingEvents/Beep.StreamingEvents.csproj
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj --filter "FullyQualifiedName~ConfigurationCentralizationRegressionTest"
dotnet test Beep.StreamingEvents.Tests/Beep.StreamingEvents.Tests.csproj --filter "KeyRegistry"
```

---

## Rollback

Delete `BeepStreamConfigFile.Keys.cs`; restore `JsonFriendlyKeys`/`NodeRecordStructuredKeys` literals in `Json.cs`; restore hand-written `KnownBindings` in `BeepStreamHostConfiguration.cs`.

---

## Follow-ups

- Any new canonical config key requires one edit in `AllKeys` — the test `KnownBindings_CanonicalKeysMatchAllKeysCanonicals` will catch any missed binding.
- Update `README.md` KEY-REGISTRY update procedure to reflect single-edit workflow (replace the 3-step procedure).
