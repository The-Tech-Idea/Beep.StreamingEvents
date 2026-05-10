# Information Architecture — Navigation Map

> Purpose: define the target side-menu structure, parent-child labels, breadcrumb rules, and page ownership model used to implement the workflow-centered UX overhaul.

---

## 1. Current Navigation Problems

### Problem 1: Parent labels hide actual capability

Examples:
- Cluster and node features exist, but the current label does not make them obvious enough.
- Governance pages exist, but their parent label is too vague.

### Problem 2: Some route families read as flat lists instead of grouped workflows

Examples:
- Monitoring is split between metrics, observability, and alert rules without a strong parent story.
- Dashboard and the cluster family need distinct ownership so operators start from the correct parent hub.

### Problem 3: Child detail pages lack an explicit navigation contract

Examples:
- Node Detail, Topic Detail, Consumer Detail, Tenant Detail, Connector Detail, and Function Detail are meaningful child pages but should never appear as top-level navigation leaves.

---

## 2. Target Advanced Side Menu

### 2.1 Dashboard

Parent purpose:
- Operational entry point and health overview.

Children:
- Overview

Notes:
- Dashboard is a summary parent, not the owner of all infrastructure pages.
- Dashboard quick actions can link into Cluster and Nodes, but topology ownership lives under that hub.

### 2.2 Streams

Parent purpose:
- Select a stream record, then inspect, publish, consume, and validate that stream through its service parent page.

Children:
- Overview
- Stream Services (single-stream parent)
- Topics
- Messages
- Consumer Groups
- Schema Registry

Important rules:
- Dashboard cards and workspace-map actions should land on the Streams overview, not directly on Topics.
- `/streams` must behave as the stream-record list, not as the service chooser itself.
- Opening a stream row must land on `/streams/records/{streamName}` before any stream-specific child page.
- Topics, Messages, Consumer Groups, and Schema Registry must return to the single-stream parent when they are opened for one stream, otherwise back to the Streams hub.

### 2.3 Cluster and Nodes

Parent purpose:
- Manage cluster membership, topology, node state, runtime hosting, and cluster-level control.

Children:
- Overview
- Cluster Topology
- Nodes
- Cluster Config
- Local Runtime
- Services

Hidden details under this parent:
- Node Detail

Important rule:
- This parent must be visible exactly as a first-class navigation area so users can immediately recognize node and cluster functionality.

Entry-point rules:
- Dashboard cards, header quick actions, and side navigation should land on the Cluster and Nodes overview, not directly on Topology or Cluster Config.
- Topology, Nodes, Cluster Config, Local Runtime, Services, and Node Detail must each provide an explicit return path back to the Cluster and Nodes hub.

### 2.4 Reliability

Parent purpose:
- Diagnose and recover from failed or delayed work.

Children:
- Dead Letter Queue
- Sagas
- Outbox

### 2.5 Monitoring and Alerts

Parent purpose:
- Watch health, metrics, traces, and alerting.

Children:
- Overview
- Metrics
- Observability
- Alert Rules

Important rules:
- Dashboard cards and side navigation should land on the Monitoring and Alerts overview, not directly on Metrics.
- Metrics, Observability, and Alert Rules must each provide an explicit return path back to the Monitoring and Alerts hub.

### 2.6 Platform and Extensions

Parent purpose:
- Build integrations, automations, queries, replication, and stateful extensions.

Children:
- Overview
- Connectors
- Functions
- BeepQL Console
- Geo-Replication
- KV / Object Store

Hidden details under this parent:
- Connector Detail
- Function Detail

Important rules:
- Dashboard cards and side navigation should land on the Platform and Extensions overview, not directly on Connectors.
- Connectors, Functions, BeepQL Console, Geo-Replication, KV / Object Store, Connector Detail, and Function Detail must each provide an explicit return path back to the Platform and Extensions hub.

### 2.7 Governance / Admin Workspace

Parent purpose:
- Configure tenants, quotas, storage, security, encryption, and broader admin controls.

Children:
- Overview
- Tenants
- Rate Limits and Quotas
- Storage
- Security and ACL
- Encryption

Hidden details under this parent:
- Tenant Detail
- Storage Backup
- Storage Partitions
- Security Users
- Security API Keys
- Security Audit
- Security Auth Config

Important rules:
- Dashboard cards and side navigation should land on the Governance / Admin Workspace overview, not directly on Tenants or Security.
- Tenants, Rate Limits and Quotas, Storage, Security and ACL, and Encryption must each provide an explicit return path back to the Governance / Admin Workspace hub.
- Security Users, Security API Keys, Security Audit, Security Auth Config, Storage Backup, Storage Partitions, and Tenant Detail should continue to route back through their immediate child page as well as the governance parent via breadcrumbs.

### 2.8 Tools and Migration

Parent purpose:
- Run one-off tools, migrations, diagnostics, and package movement.

Children:
- Overview
- Kafka Migration
- Diagnostics
- Import / Export

Important rules:
- Dashboard cards and side navigation should land on the Tools and Migration overview, not directly on Kafka Migration.
- Kafka Migration, Diagnostics, and Import / Export must each provide an explicit return path back to the Tools and Migration hub.

---

## 3. Target Beginner Side Menu

### 3.1 Start Here

Children:
- Home
- Getting Started

### 3.2 Create and Send

Children:
- Create a Topic
- View My Topics
- Send a Message
- Schemas

### 3.3 Consume

Children:
- Create a Consumer
- View My Consumers

### 3.4 Fix Problems

Children:
- Reliability Home
- Dead Letter Queue
- Sagas
- Outbox

### 3.5 Build Workflows

Children:
- Platform Home
- Create Connector
- Deploy Function
- BeepQL Console

### 3.6 Settings

Children:
- Beginner Settings
- Switch to Advanced View

---

## 4. Breadcrumb Contract

All pages should follow these breadcrumb rules.

### Hub Pages

Format:
- `Home > Parent Hub`

Examples:
- `Home > Streams`
- `Home > Streams > {streamName}`
- `Home > Cluster and Nodes`
- `Home > Governance / Admin Workspace`

### Child List Pages

Format:
- `Home > Parent Hub > Child Page`

Examples:
- `Home > Streams > Topics`
- `Home > Streams > {streamName} > Messages`
- `Home > Cluster and Nodes > Nodes`
- `Home > Governance / Admin Workspace > Security and ACL`

### Detail Pages

Format:
- `Home > Parent Hub > Child List > Detail`

Examples:
- `Home > Streams > {streamName} > Stream Record`
- `Home > Streams > {streamName} > Consumer Groups > Consumer {groupId}`
- `Home > Cluster and Nodes > Nodes > Node {nodeId}`
- `Home > Governance / Admin Workspace > Tenants > Tenant {tenantId}`

### Detail Page Requirements

Each detail page must include:

1. Breadcrumbs
2. Parent return action
3. Sibling action list
4. Related links back to the owning hub

---

## 5. Landing Page Requirements by Parent

Every parent hub should provide:

1. A short purpose statement
2. Quick stats relevant to that domain
3. A child-page action list
4. A "what happens next" or "common tasks" area
5. Related sibling links where the workflow often crosses pages

Specific expectations:

- Dashboard: health, recent issues, quick links into Streams, Cluster and Nodes, Reliability, Monitoring
- Streams: topics count, traffic summary, consumer summary, schema summary
- Cluster and Nodes: node count, unhealthy nodes, topology summary, quick actions for nodes/config/runtime
- Reliability: pending incidents, DLQ count, outbox backlog, active sagas
- Monitoring and Alerts: current status, metrics freshness, active alerts
- Platform and Extensions: active connectors, functions, replication policies, query access
- Governance / Admin Workspace: tenant count, security posture, storage health, quota summary, encryption status
- Tools and Migration: diagnostic health, import/export status, migration readiness

---

## 6. File-Level Implementation Map

The following files are the primary implementation surfaces for this navigation model:

- `Components/Layout/NavMenu.razor.cs`
- `Components/Layout/BeginnerNavMenu.razor.cs`
- `Components/Layout/NavMenu.razor`
- `Components/Layout/BeginnerNavMenu.razor`
- `Components/Layout/AdminLayout.razor`
- `Components/Pages/Cluster/*`
- `Components/Pages/Security/*`
- `Components/Pages/Storage/*`
- `Components/Pages/RateLimits/*`
- `Components/Pages/Dashboard/*`
- `Components/Pages/Beginner/*`

Supporting route and label files:

- `Constants/NavConstants.cs`
- `Constants/LegacyRouteMap.cs`

Service and workflow surfaces that should follow the same ownership model:

- `Services/Beginner/*`
- `Services/Security/*`
- `Services/Encryption/*`
- `Services/Cluster/*`
- `Services/Tools/*`

---

## 7. Recommended Implementation Order

1. Update advanced navigation labels and parent-child groupings.
2. Update beginner navigation labels and graduation links.
3. Align Cluster and Nodes landing pages and related links.
4. Align Monitoring and Alerts landing and sibling links.
5. Align Governance / Admin Workspace landing and sibling links.
6. Add breadcrumb and related-link contracts to detail pages.

---

## 8. Non-Negotiable Outcomes

1. Node and cluster functionality must be obvious in the side menu.
2. Parent-child relationships must be visible both in navigation and on the page itself.
3. A user must be able to understand where they are, what the parent is, and what the next sibling actions are.
4. The navigation model must group pages by user outcome, not just by technical subsystem names.

This document is the canonical navigation reference for the UX overhaul workstream.