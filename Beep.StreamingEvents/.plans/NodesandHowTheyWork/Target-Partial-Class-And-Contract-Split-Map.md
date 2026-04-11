# Target Partial-Class and Contract Split Map

**Date**: 2026-04-08  
**Scope**: Exact file-level split targets for the first Phase 01 implementation slice

---

## Purpose

This document turns the earlier planning work into an implementation-ready file map.

The earlier documents answer:

- which subsystem a file belongs to
- which fields belong to config, membership, runtime health, or projection
- which write paths currently mutate those fields

This document answers the next question:

> Which files should actually be split first, and what should each resulting file own?

Use this together with:

- [File-Responsibility-Subsystem-Matrix.md](File-Responsibility-Subsystem-Matrix.md)
- [Canonical-Node-Contract-And-State-Ownership.md](Canonical-Node-Contract-And-State-Ownership.md)
- [Node-Lifecycle-Sequences-And-Write-Paths.md](Node-Lifecycle-Sequences-And-Write-Paths.md)
- [Phase-01-Node-Identity-And-Membership-Plan.md](Phase-01-Node-Identity-And-Membership-Plan.md)

---

## Split rules

### 1. Use partial classes for large behavior-heavy types

Apply partial-class decomposition to types like [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs), where one class currently contains distinct behavior clusters.

### 2. Do not force tiny DTOs into artificial partials

For small contract types such as [NodeSpec.cs](../../Engine/NodeSpec.cs), [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs), and [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs), prefer one public type per file first.

If those types later grow enough to justify partials, split them by ownership boundary, not by arbitrary property count.

### 3. Split interfaces by ownership, not by transport style

[INodeRepository.cs](../../Engine/INodeRepository.cs) is not mainly a problem because it is async. It is a problem because it mixes:

- operator projection persistence
- config persistence
- probe settings
- sync registry mutation and reads through [INodeRegistry.cs](../../Engine/INodeRegistry.cs)

That is the boundary that should be corrected.

---

## Exact Phase 01 split targets

## A. [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs)

### Why it must split

The current file mixes:

- node lifecycle writes
- cluster binding writes
- config file I/O
- query and summary projection
- discovery orchestration
- record and projection mapping helpers
- discovery URL normalization helpers

This is the clearest candidate for a partial-class decomposition.

### Target files

1. `NodeAdminManager.cs`
   - Keep constructor, fields, and class-level summary only.

2. `NodeAdminManager.Lifecycle.cs`
   - `RegisterNodeAsync`
   - `RemoveNodeAsync`
   - `UpdateNodeAsync`
   - `SetNodeRoleAsync`
   - `SetNodeStorageAsync`

3. `NodeAdminManager.Cluster.cs`
   - `CreateClusterAsync`
   - `AssignNodeToClusterAsync`
   - `RemoveNodeFromClusterAsync`

4. `NodeAdminManager.ConfigIO.cs`
   - `GetConfigFilePath`
   - `SaveNodeConfigAsync`
   - `LoadNodeConfigAsync`
   - `RecordToConfigFile`

5. `NodeAdminManager.Query.cs`
   - `GetAllNodes`
   - `GetNode`
   - `GetNodeSummariesAsync`
   - `MapRegisteredNodeAsync`
   - `MapRegisteredNode`

6. `NodeAdminManager.Discovery.cs`
   - `DiscoverNodesAsync`
   - `BuildDiscoveryCandidates`
   - `ExpandDiscoveryAddress`
   - `NormalizeDiscoveryUrl`
   - `BuildDiscoveryKey`

7. `NodeAdminManager.Mapping.cs`
   - `SpecToRecord`
   - `MergeRecord`
   - `ApplyStorageConfig`
   - `SpecToRegistryEntry`

### Required implementation rule

Do the partial split first without changing public behavior.

Then narrow dependencies and typing inside the new files. Do not combine structural decomposition and semantic rewrites in the same first patch.

---

## B. [NodeSpec.cs](../../Engine/NodeSpec.cs)

### Current issue

The file contains three separate public contracts:

- `NodeSpec`
- `ClusterSpec`
- `NodeAdminResult`

These are small types, so partials would add noise rather than clarity.

### Target files

1. `NodeSpec.cs`
   - Keep only `NodeSpec`.

2. `ClusterSpec.cs`
   - Move `ClusterSpec` into its own file.

3. `NodeAdminResult.cs`
   - Move `NodeAdminResult` into its own file.

### Phase 01 semantic target

Within `NodeSpec`, Phase 01 should move toward bootstrap intent only:

- stable identity
- intended role
- advertised endpoint
- bootstrap storage settings
- bootstrap cluster-seed settings

It should not become the live membership record.

---

## C. [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs)

### Current issue

The file is small enough to stay single-file for now, but it currently mixes:

- identity and labeling
- topology hints
- runtime health projection
- operator registry metadata

### Target shape for Phase 01

Keep one file initially, but regroup the contract around projection ownership:

1. Identity and endpoint
   - `NodeId`
   - `Url`
   - `Label`

2. Topology hint
   - typed role
   - `LeaderUrl`

3. Runtime projection
   - projected runtime status
   - `TopicCount`
   - `Uptime`
   - `Version`
   - `LastProbed`

4. Registry metadata
   - `RegisteredAt`

### Phase 01 rule

Do not let [RemoteNodeInfo.cs](../../Engine/RemoteNodeInfo.cs) absorb authoritative membership transitions. It is an operator projection, not the controller record.

If the type grows materially during the typed-role and projection cleanup, then split it into:

- `RemoteNodeInfo.Identity.cs`
- `RemoteNodeInfo.Projection.cs`

Do not do that before the semantic boundaries are in place.

---

## D. [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs)

### Current issue

This file is still small, but it is the real bootstrap/config contract that [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) persists.

### Target shape for Phase 01

Keep one file initially, but tighten it around bootstrap-only state:

- node identity
- intended node role
- port and advertised endpoint settings
- storage provider configuration
- cluster seed configuration
- replication defaults
- extra provider settings

### Phase 01 rule

Do not add probe-only runtime fields or controller membership fields to [NodeConfigRecord.cs](../../Engine/NodeConfigRecord.cs).

If a field changes because the node joined, failed, or was removed from the active cluster, it probably does not belong here.

---

## E. [INodeRepository.cs](../../Engine/INodeRepository.cs)

### Why it must split

The current interface combines four concerns:

1. Sync operator registry behavior through [INodeRegistry.cs](../../Engine/INodeRegistry.cs)
2. Async persistence of operator projection records
3. Async persistence of node config records
4. Probe interval and timeout settings used by [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs)

### Target contracts

1. `INodeRegistry`
   - Keep as the sync, in-process operator projection index.
   - [INodeRegistry.cs](../../Engine/INodeRegistry.cs) already exists and should remain narrow.

2. `INodeProjectionStore`
   - `GetAllNodesAsync`
   - `GetNodeAsync`
   - `UpsertNodeAsync`
   - `RemoveNodeAsync`
   - `NodeExistsAsync`
   - `UpdateNodeStatusAsync` only if projection status persistence remains needed at this layer

3. `INodeConfigStore`
   - `GetNodeConfigAsync`
   - `SaveNodeConfigAsync`
   - `RemoveNodeConfigAsync`
   - `GetNodeConfigPath`

4. `INodeProbeSettings`
   - `ProbeIntervalSeconds`
   - `ProbeTimeoutSeconds`

### Transitional rule

Keep [INodeRepository.cs](../../Engine/INodeRepository.cs) as a temporary composite contract during Phase 01 if needed for compatibility with [JsonFileNodeRepository.cs](../../Engine/JsonFileNodeRepository.cs).

New or refactored services should narrow their constructor dependencies first:

- [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) should eventually depend on config and projection persistence contracts, not the whole repository.
- [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs) should eventually depend on `INodeRegistry` plus `INodeProbeSettings`, not the whole repository.

---

## F. [INodeAdminManager.cs](../../Engine/INodeAdminManager.cs)

### Current issue

The interface itself is acceptable, but its method ordering currently reflects implementation convenience more than ownership boundaries.

### Target ordering

Keep the public API stable for Phase 01, but group the members to mirror the new partials:

1. lifecycle
2. cluster binding
3. config I/O
4. query and summaries
5. discovery

This keeps the interface mentally aligned with the split [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) implementation.

---

## G. [NodeDiscovery.cs](../../Engine/NodeDiscovery.cs)

### Current issue

Like [NodeSpec.cs](../../Engine/NodeSpec.cs), this file contains several small contracts:

- `NodeDiscoveryRequest`
- `DiscoveredNodeInfo`
- `NodeDiscoveryResult`

### Target rule

This is not a Phase 01 priority, but if the file is touched during discovery cleanup, split it into one public type per file.

Do not use partials here unless discovery contracts grow substantially.

---

## Recommended implementation order

### Step 1. Structural split only

1. Split [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) into the partial files above.
2. Split [NodeSpec.cs](../../Engine/NodeSpec.cs) into one type per file.
3. Leave behavior unchanged.

### Step 2. Narrow dependencies

1. Introduce the smaller store and settings contracts around [INodeRepository.cs](../../Engine/INodeRepository.cs).
2. Update [NodeAdminManager.cs](../../Engine/NodeAdminManager.cs) and [NodeRegistrySyncService.cs](../../Engine/NodeRegistrySyncService.cs) to depend on narrower abstractions.
3. Keep [INodeRepository.cs](../../Engine/INodeRepository.cs) as a transitional composite until the backends are migrated.

### Step 3. Apply semantic cleanup

1. Move string role fields toward the existing typed role model.
2. Separate projection status from membership state.
3. Add drain and restart/incarnation semantics in the controller-owned flow.

---

## Review gate before code changes

For each proposed new file, ask:

1. Does this file now align with exactly one ownership boundary?
2. Is the split reducing future merge pressure in Phase 01, or just multiplying files?
3. Does the split make the later typed-role and membership-authority changes easier to land independently?

If the answer is no, adjust the split map before touching code.
