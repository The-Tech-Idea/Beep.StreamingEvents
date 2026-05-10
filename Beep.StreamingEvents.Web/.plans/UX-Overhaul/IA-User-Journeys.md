# Information Architecture — User Journeys

> Purpose: define the intended page flow for the main user personas so menus, landing pages, and page transitions follow user outcomes instead of subsystem lists.

---

## 1. Journey Rules

1. A journey should begin on a landing page or hub, not on a random detail screen.
2. Each step should make the next action obvious.
3. Recovery paths must stay in the same parent family whenever possible.
4. Beginner journeys should reveal advanced destinations explicitly instead of forcing discovery through unrelated menus.
5. Cluster and node operations are one journey family and should be documented as such.

---

## 2. Persona: Beginner Builder

### Goal

Create a first topic, send a test message, create a consumer, and understand what to do if something goes wrong.

### Primary Flow

| Step | Page | User Outcome | Next Step |
|---|---|---|---|
| 1 | `/beginner` | See current health and choose the next task | `/beginner/getting-started` or `/beginner/create-topic` |
| 2 | `/beginner/getting-started` | Understand the product and the basic workflow | `/beginner/create-topic` |
| 3 | `/beginner/create-topic` | Create the first stream/topic | `/beginner/my-topics` |
| 4 | `/beginner/my-topics` | Verify the topic exists and inspect the simple list | `/beginner/send-message` |
| 5 | `/beginner/send-message` | Publish a test message | `/beginner/create-consumer` |
| 6 | `/beginner/create-consumer` | Create a consumer to process messages | `/beginner/my-consumers` |
| 7 | `/beginner/my-consumers` | Verify the consumer exists and understand its state | `/beginner/reliability` |
| 8 | `/beginner/reliability` | Learn where to check for failures or backlog | `/beginner/dlq`, `/beginner/outbox`, or `/beginner/sagas` |

### Recovery Flow

| Problem | Entry Page | Recovery Page | Advanced Destination |
|---|---|---|---|
| Message did not process | `/beginner/my-consumers` | `/beginner/reliability` | `/reliability/dlq` or `/streams/consumers` |
| Message went to dead letter queue | `/beginner/dlq` | Retry / inspect / escalate | `/reliability/dlq` |
| Workflow is stuck | `/beginner/sagas` | Inspect saga state and next step | `/reliability/sagas` |
| Delayed work is not sending | `/beginner/outbox` | Inspect backlog and status | `/reliability/outbox` |

### Graduation Rules

Use an advanced destination link when:

- The user needs full topic configuration
- The user needs message drill-in or raw payload inspection
- The user needs consumer lag and offset controls
- The user needs richer reliability tooling

---

## 3. Persona: Operator

### Goal

Monitor the health of the system, inspect stream workloads, diagnose failures, and move into cluster or platform pages when the workload or infrastructure requires it.

### Primary Flow

| Step | Page | User Outcome | Next Step |
|---|---|---|---|
| 1 | `/dashboard` | Read health, recent status, and quick summaries | `/streams`, `/monitoring`, `/platform`, or `/cluster` |
| 2 | `/streams` | Inspect the stream list and choose one stream record | `/streams/records/{streamName}` |
| 3 | `/streams/records/{streamName}` | Choose the stream-specific service you need | Stream record, messages, consumer groups, or schemas for that stream |
| 4 | `/streams/messages/{topicName}` or `/streams/consumers?topic={topicName}` | Inspect live traffic or stream-specific consumer health | Stream services or `/reliability/dlq` |
| 5 | `/monitoring/metrics` | Confirm throughput and lag trends | `/monitoring/observability` |
| 6 | `/monitoring/observability` | Check wider health and traces | `/monitoring/observability/alerts` |
| 7 | `/reliability/dlq` or `/reliability/outbox` or `/reliability/sagas` | Handle incidents and operational exceptions | Return to Streams or move to Cluster and Nodes |

### Cluster and Node Escalation Flow

| Trigger | Entry Page | Cluster Journey |
|---|---|---|
| Partition placement concern | Topic detail or dashboard | `/cluster` -> `/dashboard/topology` -> `/admin/cluster/nodes` -> node detail |
| Node appears unhealthy | `/dashboard` or `/cluster` | `/cluster` -> `/admin/cluster/nodes` -> `/admin/cluster/nodes/{nodeId}` |
| Runtime/service issue | Node detail or nodes list | `/cluster` -> `/admin/cluster/local-runtime` or `/admin/services` |
| Cluster configuration needs review | `/cluster` or topology | `/cluster` -> `/admin/cluster/config` |

### Platform and Extensions Flow

| Trigger | Entry Page | Platform Journey |
|---|---|---|
| Need to connect an external system | `/dashboard` or a topic workflow | `/platform` -> `/platform/connectors` -> connector detail |
| Need stream-side automation | Connector workflow or dashboard | `/platform` -> `/platform/functions` -> function detail |
| Need direct query or explain-plan control | Dashboard or connector workflow | `/platform` -> `/platform/query` |
| Need cross-region platform controls | Dashboard or platform workflow | `/platform` -> `/platform/geo-replication` |
| Need runtime-owned state storage | Function workflow or dashboard | `/platform` -> `/platform/kv-store` |

### Rules

- The operator should never need to guess where node operations live.
- Dashboard can suggest Cluster and Nodes, but it does not replace that hub.

---

## 4. Persona: Admin / Governance Owner

### Goal

Configure access, quotas, tenants, storage, encryption, and governance settings safely.

### Primary Flow

| Step | Page | User Outcome | Next Step |
|---|---|---|---|
| 1 | `/admin` | Read the governance summary and choose the right admin workflow | `/admin/tenants`, `/admin/security`, `/admin/storage`, `/admin/rate-limits`, or `/admin/encryption` |
| 2 | `/admin/security` | Review users, auth posture, keys, and audit status | Security child page |
| 3 | `/admin/security/users` or `/admin/security/auth` or `/admin/security/api-keys` or `/admin/security/audit` | Modify or inspect a governance control | Return to Security overview or stay in Governance hub |
| 4 | `/admin/storage` | Review provider state and storage capabilities | `/admin/storage/backup` or `/admin/storage/partitions` |
| 5 | `/admin/rate-limits` | Review quota and limit state | Related tenant or governance flow |
| 6 | `/admin/tenants` | Inspect tenant configuration and usage | Tenant detail |
| 7 | `/admin/encryption` | Manage key lifecycle and topic encryption policy | Return to Governance hub |

### Governance Rules

- Security, storage, tenants, quotas, and encryption should read as one family.
- Governance pages should cross-link to siblings because operators often move between them during one administrative task.

---

## 5. Persona: First-Run Administrator

### Goal

Complete setup, understand what the next safe page is, and avoid landing on a random advanced detail screen.

### Primary Flow

| Step | Page | User Outcome | Next Step |
|---|---|---|---|
| 1 | Setup step 1 | Configure storage foundation | Setup step 2 |
| 2 | Setup step 2 | Create admin account | Setup step 3 |
| 3 | Setup step 3 | Select authentication mode | Setup step 4 |
| 4 | Setup step 4 | Review and finalize | `/beginner` for guided start or `/dashboard` for advanced operations |
| 5 | `/auth/login` | Enter authenticated experience later | `/beginner` or `/dashboard` based on mode |

### Post-Setup Requirement

- The post-setup destination must be explicit.
- The user should see either a beginner-oriented first task or an advanced dashboard summary, not an arbitrary technical page.

---

## 6. Cross-Mode Transition Map

| Beginner Hub | Advanced Hub | Transition Trigger |
|---|---|---|
| Start Here | Dashboard | User wants richer health or topology views |
| Create and Send | Streams | User needs full topic, message, or schema control |
| Consume | Streams | User needs consumer lag, offsets, or detail views |
| Fix Problems | Reliability | User needs incident tooling beyond simplified recovery |
| Build Workflows | Platform and Extensions | User needs connector, function, query, or replication depth |
| Settings | Governance / Admin Workspace | User needs broader administrative control |

### Transition Rules

1. Each beginner page should show the advanced destination for the same domain.
2. Switching modes should preserve domain context whenever possible.
3. The user should not be dropped onto a disconnected page after switching modes.

---

## 7. Journey Gaps to Fix in the UI

### Gap 1: Cluster and Nodes needs an obvious operator journey

Required fix:
- The side menu and landing pages must expose Cluster and Nodes as a parent family.

### Gap 2: Monitoring should guide users from metrics into alerts and observability

Required fix:
- Metrics, observability, and alert rules should read as one flow.

### Gap 3: Governance tasks should allow sibling movement without hunting the menu

Required fix:
- Security, storage, quotas, tenants, and encryption overview pages should link to one another.

### Gap 4: Beginner pages need explicit advanced handoff links

Required fix:
- Each beginner workflow page should name the advanced page for the same area.

Progress:
- `/beginner` and `/beginner/getting-started` now call out Monitoring explicitly.
- `/beginner/create-topic` now exposes the matching advanced Topics page before users leave the creation workflow.
- `/beginner/my-topics` now exposes the matching advanced Topics page instead of relying only on per-topic details.
- `/beginner/send-message` now exposes the matching advanced Messages page before users leave the beginner publish flow.
- `/beginner/create-consumer` now exposes the matching advanced Consumer Groups page before users leave the creation workflow.
- `/beginner/my-consumers` now exposes the matching advanced Consumer Groups page instead of relying only on per-group details.
- `/beginner/connectors/create` now exposes the matching advanced Connectors page before users leave the beginner connector workflow.
- `/beginner/functions/deploy` now exposes the matching advanced Functions page before users leave the beginner function workflow.
- `/beginner/platform` now hands off to the Platform and Extensions hub.
- `/beginner/reliability` now hands off to the Reliability hub.
- `/beginner/reliability/overview` now exposes the matching advanced Reliability page instead of leaving the secondary reliability overview beginner-only.
- `/beginner/settings` now hands off to Governance / Admin Workspace.
- `/beginner/dlq`, `/beginner/dlq/retry`, `/beginner/outbox`, and `/beginner/sagas` now expose advanced exits that preserve the active recovery context.
- `/beginner/query` now exposes the matching advanced BeepQL console instead of leaving query users in beginner-only flow.
- The create-topic, send-message, create-consumer, create-connector, deploy-function, reliability-overview, and retry-DLQ handoffs have all been browser-verified after switching mode from beginner to advanced.

This document is the canonical journey reference for menu, landing-page, and page-to-page flow changes.