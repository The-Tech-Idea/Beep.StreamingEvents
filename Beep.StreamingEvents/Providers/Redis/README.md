# Redis Provider (Planned)

Distributed fast-state provider optimised for low-latency, high-throughput scenarios
where multiple nodes share state across a cluster.

## Concern Coverage

| Concern | Class (planned) | Redis Structure | Notes |
|---------|-----------------|-----------------|-------|
| Idempotency store | `RedisIdempotencyStore` | `SET key EX ttl NX` | Atomic claim — NX guarantees single-winner |
| Dead letter writer | `RedisDeadLetterWriter` | Sorted Set per topic | Score = timestamp, easy range queries |
| Checkpoint store | `RedisCheckpointStore` | Hash per consumer group | Field = partition, Value = offset |
| Distributed lock | `RedisDistributedLock` | Redlock pattern | SET NX PX with random token |
| Leader election | `RedisLeaderElection` | Key + TTL heartbeat | Lease-based via SET NX + periodic refresh |
| Outbox store | `RedisOutboxStore` | Stream per topic | XADD for append, XACK for dispatch confirmation |

## Implementation Roadmap

### Phase A — Core (idempotency + lock)
1. Add `StackExchange.Redis` package reference (conditional TFM item group).
2. Implement `RedisIdempotencyStore : IIdempotencyStore`.
   - `TryClaimAsync` → `SET key EX {window.TotalSeconds} NX` — returns true on success.
   - `ReleaseAsync` → `DEL key`.
   - `IsSeenAsync` → `EXISTS key`.
3. Implement `RedisDistributedLock : IDistributedLock`.
   - Redlock single-instance variant with random token.
4. Register `"redis"` in `BeepStreaming.ResolveProviders` for idempotency + leader election.

### Phase B — Checkpoint + DLQ
5. `RedisCheckpointStore` — HSET/HGET per group:partition.
6. `RedisDeadLetterWriter` — ZADD sorted set with UNIX-ms score.
   - `GetFailedAsync` → ZRANGEBYSCORE.
   - `ReplayAsync` → remove from DLQ + re-publish.
7. Integration tests against Redis (Docker Compose or Testcontainers).

### Phase C — Outbox + streaming
8. `RedisOutboxStore` — XADD / XREAD for durable outbox relay.
9. Optional Pub/Sub broker adapter for simple single-Redis topologies.

## Schema / Key Layout

```
beep:idem:{key}                    → "1"  (TTL = window)
beep:lock:{resource}               → "{token}"  (PX = lease ms)
beep:ckpt:{group}                  → Hash { partition → offset }
beep:dlq:{topic}                   → SortedSet { score=ts, member=json }
beep:outbox:{topic}                → Stream entries
```

## Operational Prerequisites

- **Redis 6.0+** (for ACL and improved SET options).
- **Persistence**: AOF recommended for outbox/DLQ durability; RDB-only acceptable for idempotency (ephemeral by design).
- **Memory policy**: `allkeys-lru` or `volatile-ttl` — idempotency keys use TTL, so volatile policies are safe.
- **Cluster mode**: supported — all keys use `{topic}` hash tags to ensure co-location.
- **Monitoring**: track `used_memory`, `evicted_keys`, `connected_clients` via Redis INFO.

## Config Keys

```properties
redis.connection=localhost:6379
redis.password=
redis.database=0
redis.key.prefix=beep
redis.ssl=false
redis.connect.timeout=5s
redis.sync.timeout=1s
```

## NuGet Package

- `StackExchange.Redis` (latest stable)

## Status

**Not yet implemented.** Roadmap defined in enhancement plan Phase 06.
