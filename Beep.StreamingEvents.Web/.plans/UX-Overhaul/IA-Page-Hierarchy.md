# Information Architecture — Page Hierarchy

> Purpose: define the canonical parent-child page structure for the dual-mode web UI before more menu or page rewrites land.
> Scope: `Beep.StreamingEvents.Web.Web/Components/Pages/**/*`, `Components/Layout/**/*`, and route ownership in `Constants/NavConstants.cs`.

---

## 1. Architecture Rules

1. Every visible page belongs to exactly one parent workflow hub.
2. Side menus should show parents and direct children, not scattered feature leaves.
3. Detail pages such as Topic Detail, Consumer Detail, Node Detail, Tenant Detail, and Schema Detail are child-detail routes. They should not be top-level menu entries.
4. Every parent hub needs a landing page, hero summary, related links, and a clear next-step path.
5. Beginner pages must map to advanced destinations so users can graduate without getting lost.
6. Cluster and node functionality must be visible as a first-class parent area. It cannot stay buried under a generic technical bucket.
7. Dashboard quick links may duplicate entry into a hub, but every route still has one canonical owner parent.

---

## 2. Top-Level Entry Points

| Entry | Mode | Purpose | Notes |
|---|---|---|---|
| `/beginner` | Beginner | Guided task-first home | Primary landing page for non-expert users |
| `/beginner/getting-started` | Beginner | Post-setup orientation | Should remain permanently linked from beginner navigation |
| `/dashboard` | Advanced | Operational overview | Primary advanced landing page |
| `/platform` | Advanced | Platform and extensions hub | Canonical parent for connectors, functions, BeepQL, geo-replication, and KV/Object Store |
| `/admin` | Advanced | Governance and admin hub | Canonical parent for tenants, quotas, storage, security, and encryption |
| `/cluster` | Advanced | Cluster and nodes hub | Canonical parent for topology, nodes, cluster config, local runtime, and services |
| `/dashboard/topology` | Advanced | Visual cluster view | Canonical child of Cluster and Nodes; may also be quick-linked from Dashboard |
| `/auth/login` | Shared | Admin entry | Entry into protected administration workflows |
| `/auth/logout` | Shared | Exit flow | Ends the authenticated admin session |
| `/setup/wizard-step*` | First-run | Setup workflow | Separate setup layout and not part of regular menu navigation |

---

## 3. Advanced Mode Hierarchy

### 3.1 Dashboard

- Overview: `/dashboard`
- Topology quick view: `/dashboard/topology`

Purpose:
- Show platform health, recent activity, and the quickest entry points into the active work hubs.

Notes:
- Dashboard is not the owner of all operational pages.
- Topology may remain visible here as a quick operational shortcut, but the canonical parent for topology ownership is Cluster and Nodes.

### 3.2 Streams

- Overview: `/streams`
- Stream Services: `/streams/records/{streamName}`
  - Stream Record: `/streams/topics/{topicName}`
  - Messages: `/streams/messages/{topicName}`
  - Consumer Groups: `/streams/consumers?topic={topicName}`
    - Consumer Detail: `/streams/consumers/{groupId}?topic={topicName}`
  - Schema Registry: `/streams/schemas?stream={topicName}`
    - Schema Detail: `/streams/schemas/{subject}?stream={topicName}`
- Topics: `/streams/topics`
  - Topic Detail: `/streams/topics/{topicName}`
- Messages: `/streams/messages`
  - Topic Messages: `/streams/messages/{topicName}`
  - Query-string topic drill-in: `/streams/messages?topic={topicName}`
- Consumer Groups: `/streams/consumers`
  - Consumer Detail: `/streams/consumers/{groupId}`
- Schema Registry: `/streams/schemas`
  - Schema Detail: `/streams/schemas/{subject}`

Purpose:
- Own the full publish, inspect, consume, and validate workflow for stream data, starting from a stream-record list and then drilling into a single-stream parent page.

Why this parent exists:
- These pages are tightly related around stream lifecycle rather than infrastructure control.

Landing-page behavior:
- Show stream inventory summary, consumer-group coverage, schema posture, and the next actions: inspect topics, browse messages, review consumer lag, validate schema changes.

### 3.3 Cluster and Nodes

- Overview: `/cluster`
- Cluster Topology: `/dashboard/topology`
- Nodes: `/admin/cluster/nodes`
  - Node Detail: `/admin/cluster/nodes/{nodeId}`
- Cluster Config: `/admin/cluster/config`
- Local Runtime: `/admin/cluster/local-runtime`
- Services: `/admin/services`

Purpose:
- Own cluster shape, topology, membership, node health, node lifecycle, runtime hosting, and service control.

Why this parent must be explicit:
- Node-related functionality already exists, but it is not obvious in the side menu when grouped under a generic technical label.
- Users need to recognize that topology, nodes, cluster config, runtime, and services are one operational family.

Required landing-page behavior:
- Show cluster status summary, node count, unhealthy nodes, topology quick link, and the next actions: inspect nodes, add node, rebalance, review runtime state.

Entry-point rule:
- Dashboard quick actions and side navigation should land on `/cluster`, not directly on `/dashboard/topology` or `/admin/cluster/config`.

### 3.4 Reliability

- Overview: `/reliability`
- Dead Letter Queue: `/reliability/dlq`
- Sagas: `/reliability/sagas`
- Outbox: `/reliability/outbox`

Purpose:
- Own failure recovery, delayed work visibility, and long-running workflow monitoring.

### 3.5 Monitoring and Alerts

- Overview: `/monitoring`
- Metrics: `/monitoring/metrics`
- Observability: `/monitoring/observability`
- Alert Rules: `/monitoring/observability/alerts`

Purpose:
- Own live health, time-series metrics, traces/observability, and alerting.

Landing-page behavior:
- Show node health summary, alert posture, enabled capabilities, and the next actions: inspect metrics, open observability, tune alert rules.

### 3.6 Platform and Extensions

- Overview: `/platform`
- Connectors: `/platform/connectors`
  - Connector Detail: `/platform/connectors/{name}`
- Functions: `/platform/functions`
  - Function Detail: `/platform/functions/{name}`
- BeepQL Console: `/platform/query`
- Geo-Replication: `/platform/geo-replication`
- KV / Object Store: `/platform/kv-store`

Purpose:
- Own integration, compute, automation, query, replication, and state extension workflows.

Landing-page behavior:
- Show integration inventory, running function posture, replication reach, and state-bucket availability, plus the next actions: deploy a connector, deploy a function, open BeepQL, inspect remote clusters, or manage KV/Object Store buckets.

Entry-point rule:
- Dashboard cards and side navigation should land on `/platform`, not directly on `/platform/connectors`.

### 3.7 Governance / Admin Workspace

- Overview: `/admin`
- Tenants: `/admin/tenants`
  - Tenant Detail: `/admin/tenants/{tenantId}`
- Rate Limits and Quotas: `/admin/rate-limits`
- Storage: `/admin/storage`
  - Backup: `/admin/storage/backup`
  - Partitions: `/admin/storage/partitions`
- Security and ACL: `/admin/security`
  - Users: `/admin/security/users`
  - API Keys: `/admin/security/api-keys`
  - Audit: `/admin/security/audit`
  - Auth Config: `/admin/security/auth`
- Encryption: `/admin/encryption`

Purpose:
- Own governance, tenant control, storage administration, access control, quotas, and encryption policy.

Why rename this parent:
- The current label Workspace Control is too vague. Governance or Admin Workspace makes the child relation clearer.

Landing-page behavior:
- Show tenant coverage, quota posture, storage provider state, security posture, and key inventory, plus the next actions: inspect tenants, adjust limits, review storage, open security, or rotate encryption keys.

Entry-point rule:
- Dashboard cards and side navigation should land on `/admin`, not directly on `/admin/tenants` or `/admin/security`.

### 3.8 Tools and Migration

- Overview: `/tools`
- Kafka Migration: `/tools/migration`
- Diagnostics: `/tools/diagnostics`
- Import / Export: `/tools/import-export`

Purpose:
- Own one-off operational tools, migrations, diagnostics, and package movement.

---

## 4. Beginner Mode Hierarchy

### 4.1 Start Here

- Home: `/beginner`
- Getting Started: `/beginner/getting-started`

Purpose:
- Orient the user, explain what the product does, and offer the next best task.

### 4.2 Create and Send

- Create a Topic: `/beginner/create-topic`
- View My Topics: `/beginner/my-topics`
- Send a Message: `/beginner/send-message`
- Schemas: `/beginner/schemas`

Purpose:
- Cover the first successful publish workflow from concept to test message.

### 4.3 Consume

- Create a Consumer: `/beginner/create-consumer`
- View My Consumers: `/beginner/my-consumers`

Purpose:
- Cover consumer creation, basic lag awareness, and verification that work is flowing.

### 4.4 Fix Problems

- Reliability Home: `/beginner/reliability`
- Dead Letter Queue: `/beginner/dlq`
- Sagas: `/beginner/sagas`
- Outbox: `/beginner/outbox`

Purpose:
- Give the user a safe recovery path when work is delayed, failed, or blocked.

### 4.5 Build Workflows

- Platform Home: `/beginner/platform`
- Create Connector: `/beginner/connectors/create`
- Deploy Function: `/beginner/functions/deploy`
- BeepQL Console: `/beginner/query`

Purpose:
- Introduce higher-level integration and automation without exposing the full advanced platform surface too early.

### 4.6 Settings

- Beginner Settings: `/beginner/settings`

Purpose:
- Hold mode switching, preferences, and beginner-safe configuration.

---

## 5. Beginner to Advanced Destination Map

| Beginner Page | Advanced Destination | Reason |
|---|---|---|
| Home | Dashboard | Same health and summary intent at a higher fidelity |
| Create a Topic / My Topics | Streams > Topics | Topic creation and management graduates into the full topics surface |
| Send a Message | Streams > Messages | Message production and inspection belong together in advanced mode |
| Create a Consumer / My Consumers | Streams > Consumer Groups | Consumer lifecycle and lag drill-in move here |
| Schemas | Streams > Schema Registry | Same domain, fuller controls |
| Reliability Home / DLQ / Sagas / Outbox | Reliability | Same operational family, deeper controls |
| Platform Home / Create Connector / Deploy Function / Query | Platform and Extensions | Same domain, more configuration depth |
| Beginner Settings | Governance / Admin Workspace or user settings shell | Graduation point for more advanced controls |

---

## 6. Hidden Detail Routes That Need Strong Parent Context

These routes should not be first-class side-menu links, but they must show breadcrumbs, a parent return path, and related sibling actions.

- Topic Detail
- Consumer Detail
- Schema Detail
- Node Detail
- Tenant Detail
- Connector Detail
- Function Detail

Required detail-page rules:

1. Show `Parent > Child List > Detail` breadcrumb.
2. Show a clear return button to the parent list.
3. Show related sibling actions from the same parent family.
4. Never strand the user on a detail screen with no visible path back to the owning hub.

---

## 7. Gaps This Map Identifies

### Gap 1: Cluster and node ownership is not explicit enough in the current advanced menu

Current problem:
- Node and cluster features exist, but the parent naming does not make them obvious.

Required correction:
- Promote Cluster and Nodes to an explicit parent label in advanced navigation.

### Gap 2: Monitoring is still more feature-list than workflow hub

Current problem:
- Metrics, observability, and alerts exist, but the menu relation is not strong enough.

Required correction:
- Use Monitoring and Alerts as a parent with a landing page and child list.

### Gap 3: Governance pages are real but read as scattered controls

Current problem:
- Tenants, rate limits, storage, security, and encryption are related, but their parent label is not self-explanatory.

Required correction:
- Use Governance or Admin Workspace as the parent identity.

### Gap 4: Beginner graduation is implied instead of documented

Current problem:
- Users can switch modes, but there is not yet a canonical map for what page they should open next.

Required correction:
- Every beginner page should expose its advanced destination.

---

## 8. Implementation Ownership

Primary files to revise when implementing this map:

- `Components/Layout/NavMenu.razor.cs`
- `Components/Layout/BeginnerNavMenu.razor.cs`
- `Components/Layout/AdminLayout.razor` and related shell components
- Landing and overview pages for Dashboard, Cluster/Nodes, Monitoring, Security, Storage, and beginner workflow hubs
- `Constants/NavConstants.cs` only if route ownership or naming helpers need to expand; labels can change without route changes

This document is the canonical hierarchy reference for those changes.