# Phase 17 — Geo-Replication (R3)

**Goal**: Register remote clusters, create and manage replication policies, monitor cross-region
data sync, and trigger manual failovers from the CLI.

**Estimated effort**: 3 days
**Prerequisite**: Phase 0 (DI), Phase 4 (cluster concepts). `IStreamingAdminService` Geo methods
must be available in the engine.

---

## R3 Service Methods Used

From `IStreamingAdminService`:
```csharp
// Clusters
ListRemoteClustersAsync()                                → IReadOnlyList<RemoteClusterDto>
RegisterClusterAsync(RegisterClusterViewModel)            → RemoteClusterDto
RemoveClusterAsync(string clusterId)                      → bool
// Policies
ListReplicationPoliciesAsync()                            → IReadOnlyList<ReplicationPolicyDto>
CreateReplicationPolicyAsync(CreateReplicationPolicyViewModel) → ReplicationPolicyDto
DeleteReplicationPolicyAsync(string policyName)           → bool
// Status & Control
GetReplicationStatusAsync(string policyName)              → ReplicationStatusDto
PauseReplicationAsync(string policyName)                  → bool
ResumeReplicationAsync(string policyName)                 → bool
TriggerFailoverAsync(string policyName)                   → bool
```

---

## Command Tree

```
beep-stream geo cluster list                         All remote clusters
beep-stream geo cluster register [options]           Register a new remote cluster
    --id <clusterId>  --endpoint <url>  --region <name>
    --role <Primary|Secondary>  --token <auth>
beep-stream geo cluster remove <clusterId>  [--confirm]

beep-stream geo policy list                          All replication policies
beep-stream geo policy create [options]              Create replication rule
    --name <policyName>  --source <clusterId>  --target <clusterId>
    --mode <Async|Sync|Snapshot>  --conflict <LastWriteWins|SourceWins|TargetWins>
    --topics "t1,t2,..."
beep-stream geo policy delete <policyName>  [--confirm]
beep-stream geo policy status <policyName>           Replication throughput/lag/errors

beep-stream geo pause    <policyName>                Pause replication
beep-stream geo resume   <policyName>                Resume replication
beep-stream geo failover <policyName>  [--confirm]   Trigger manual failover
```

REPL aliases: `geo cluster list`, `geo policy status <name>`, etc.

---

## Command Details

### `geo cluster list`

```
Remote Clusters (2)
┌──────────────┬──────────────────────┬──────────┬───────────┬──────────┬───────────┬──────────┐
│ Cluster ID   │ Endpoint             │ Region   │ Role      │ Health   │ Last HB   │ RTT (ms) │
├──────────────┼──────────────────────┼──────────┼───────────┼──────────┼───────────┼──────────┤
│ us-east-01   │ https://us-east:9090 │ us-east  │ Primary   │ ✓ Healthy│ 2s ago    │ 12       │
│ eu-west-01   │ https://eu-west:9090 │ eu-west  │ Secondary │ ✓ Healthy│ 5s ago    │ 45       │
└──────────────┴──────────────────────┴──────────┴───────────┴──────────┴───────────┴──────────┘
```

### `geo policy status <name>`

```
Replication Policy: orders-to-eu
  Source → Target : us-east-01 → eu-west-01
  Mode            : Async
  Active          : ✓ Yes
  Throughput      : 1,240 msg/s
  Total Replicated: 4,521,003
  Errors          : 0
  Uptime          : 3d 14h 22m
```

---

## Deliverables

- [ ] `Commands/Geo/GeoClusterListCommand.cs`
- [ ] `Commands/Geo/GeoClusterRegisterCommand.cs`
- [ ] `Commands/Geo/GeoClusterRemoveCommand.cs`
- [ ] `Commands/Geo/GeoPolicyListCommand.cs`
- [ ] `Commands/Geo/GeoPolicyCreateCommand.cs`
- [ ] `Commands/Geo/GeoPolicyDeleteCommand.cs`
- [ ] `Commands/Geo/GeoPolicyStatusCommand.cs`
- [ ] `Commands/Geo/GeoPauseCommand.cs`
- [ ] `Commands/Geo/GeoResumeCommand.cs`
- [ ] `Commands/Geo/GeoFailoverCommand.cs`
- [ ] `Rendering/GeoClusterTableRenderer.cs`
- [ ] `Rendering/GeoReplicationStatusRenderer.cs`
- [ ] Register `geo` branch in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`
