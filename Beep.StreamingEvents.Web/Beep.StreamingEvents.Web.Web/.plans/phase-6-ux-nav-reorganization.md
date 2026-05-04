# Phase 6 — UX: Advanced Nav Reorganization

> **Goal:** Replace 24+ flat nav links with collapsible `MudNavGroup` sections so the Admin shell is scannable and not overwhelming. Rarely-used items are hidden until needed; critical paths (Dashboard, Streams, Monitoring) remain one-click.

---

## Problem Statement

The current `NavMenu.razor` has **24 links in 7 flat sections**. Every link is always visible regardless of context. This is the nav structure an operator from the Confluent Control Center era would recognize — but it is hostile to anyone who is not already an expert.

| Problem | Impact |
|---------|--------|
| ADMIN section has 7 links at the same visual weight as 2-link sections | Users cannot tell what is important |
| PLATFORM has 5 advanced links (Geo-Replication, KV Store) always visible | Distracts from core workflow |
| TOOLS (Migration, Diagnostics, Import/Export) are rarely used but always shown | Adds noise to every page load |
| No collapsing — the sidebar is a wall of text on first visit | New operators feel lost |

---

## Target Nav Structure

Groups that are **expanded by default** are the daily-driver sections.  
Groups that are **collapsed by default** are used occasionally or by specialists.

```
DASHBOARD (flat, always visible)
  ◉ Overview
  ◉ Topology

▼ STREAMS (MudNavGroup, expanded)
    Topics
    Messages
    Consumer Groups
    Schema Registry

▶ RELIABILITY (MudNavGroup, collapsed)
    Dead Letter Queue
    Sagas
    Outbox

▼ MONITORING (MudNavGroup, expanded)
    Metrics
    Observability
    Alert Rules

▶ PLATFORM (MudNavGroup, collapsed)
    Connectors
    Functions
    BeepQL Console
    Geo-Replication
    KV / Object Store

▶ CLUSTER (MudNavGroup, collapsed)
    Cluster Config
    Nodes
    Local Runtime
    Services

▶ ADMIN (MudNavGroup, collapsed)
    Tenants
    Rate Limits
    Storage
    Security & ACL
    Encryption

▶ TOOLS (MudNavGroup, collapsed)
    Kafka Migration
    Diagnostics
    Import / Export
```

**Net change:** 24 flat links → 2 always-visible + 8 groups. First-time view shows ~8 items; daily operator sees 2 + 2 expanded groups = ~9 items.

---

## Affected Files

| File | Change Type |
|------|-------------|
| `Components/Layout/NavMenu.razor` | Full rewrite — flat links → `MudNavGroup` |

No constants, services, or code-behind files are affected.

---

## Task List

### 6.1 — DASHBOARD section (flat, no group)

Keep the two Dashboard links **above** any groups as always-visible anchors. Use `Match="NavLinkMatch.All"` on Overview only.

```razor
<div class="beep-nav-section-header">DASHBOARD</div>

<MudNavLink Href="@NavConstants.Dashboard"
            Match="NavLinkMatch.All"
            Icon="@Icons.Material.Filled.Dashboard">Overview</MudNavLink>

<MudNavLink Href="@NavConstants.Topology"
            Icon="@Icons.Material.Filled.Hub">Topology</MudNavLink>

<MudDivider Class="my-1" />
```

---

### 6.2 — STREAMS group (expanded by default)

```razor
<MudNavGroup Title="Streams"
             Icon="@Icons.Material.Filled.Stream"
             Expanded="true"
             Class="beep-nav-group">
    <MudNavLink Href="@NavConstants.Topics"
                Icon="@Icons.Material.Filled.Topic">Topics</MudNavLink>
    <MudNavLink Href="@NavConstants.Messages"
                Icon="@Icons.Material.Filled.Message">Messages</MudNavLink>
    <MudNavLink Href="@NavConstants.Consumers"
                Icon="@Icons.Material.Filled.Group">Consumer Groups</MudNavLink>
    <MudNavLink Href="@NavConstants.Schemas"
                Icon="@Icons.Material.Filled.Schema">Schema Registry</MudNavLink>
</MudNavGroup>
```

---

### 6.3 — RELIABILITY group (collapsed by default)

```razor
<MudNavGroup Title="Reliability"
             Icon="@Icons.Material.Filled.HealthAndSafety"
             Expanded="false"
             Class="beep-nav-group">
    <MudNavLink Href="@NavConstants.Dlq"
                Icon="@Icons.Material.Filled.ErrorOutline">Dead Letter Queue</MudNavLink>
    <MudNavLink Href="@NavConstants.Sagas"
                Icon="@Icons.Material.Filled.AccountTree">Sagas</MudNavLink>
    <MudNavLink Href="@NavConstants.Outbox"
                Icon="@Icons.Material.Filled.Outbox">Outbox</MudNavLink>
</MudNavGroup>
```

---

### 6.4 — MONITORING group (expanded by default)

```razor
<MudNavGroup Title="Monitoring"
             Icon="@Icons.Material.Filled.MonitorHeart"
             Expanded="true"
             Class="beep-nav-group">
    <MudNavLink Href="@NavConstants.Metrics"
                Icon="@Icons.Material.Filled.BarChart">Metrics</MudNavLink>
    <MudNavLink Href="@NavConstants.Observability"
                Icon="@Icons.Material.Filled.TrackChanges">Observability</MudNavLink>
    <MudNavLink Href="@NavConstants.AlertRules"
                Icon="@Icons.Material.Filled.NotificationsActive">Alert Rules</MudNavLink>
</MudNavGroup>
```

---

### 6.5 — PLATFORM group (collapsed by default)

```razor
<MudNavGroup Title="Platform"
             Icon="@Icons.Material.Filled.Hub"
             Expanded="false"
             Class="beep-nav-group">
    <MudNavLink Href="@NavConstants.Connectors"
                Icon="@Icons.Material.Filled.Cable">Connectors</MudNavLink>
    <MudNavLink Href="@NavConstants.Functions"
                Icon="@Icons.Material.Filled.Functions">Functions</MudNavLink>
    <MudNavLink Href="@NavConstants.Query"
                Icon="@Icons.Material.Filled.Terminal">BeepQL Console</MudNavLink>
    <MudNavLink Href="@NavConstants.GeoReplication"
                Icon="@Icons.Material.Filled.Public">Geo-Replication</MudNavLink>
    <MudNavLink Href="@NavConstants.KvStore"
                Icon="@Icons.Material.Filled.ViewList">KV / Object Store</MudNavLink>
</MudNavGroup>
```

---

### 6.6 — CLUSTER group (collapsed by default)

Splits the existing ADMIN section's cluster-specific links into their own group.

```razor
<MudNavGroup Title="Cluster"
             Icon="@Icons.Material.Filled.Dns"
             Expanded="false"
             Class="beep-nav-group">
    <MudNavLink Href="@NavConstants.ClusterConfig"
                Icon="@Icons.Material.Filled.Settings">Cluster Config</MudNavLink>
    <MudNavLink Href="@NavConstants.Nodes"
                Icon="@Icons.Material.Filled.Memory">Nodes</MudNavLink>
    <MudNavLink Href="@NavConstants.LocalRuntime"
                Icon="@Icons.Material.Filled.Computer">Local Runtime</MudNavLink>
    <MudNavLink Href="@NavConstants.AdminServices"
                Icon="@Icons.Material.Filled.SettingsInputComponent">Services</MudNavLink>
</MudNavGroup>
```

---

### 6.7 — ADMIN group (collapsed by default)

Multi-tenant and security admin — infrequently accessed.

```razor
<MudNavGroup Title="Admin"
             Icon="@Icons.Material.Filled.AdminPanelSettings"
             Expanded="false"
             Class="beep-nav-group">
    <MudNavLink Href="@NavConstants.Tenants"
                Icon="@Icons.Material.Filled.Business">Tenants</MudNavLink>
    <MudNavLink Href="@NavConstants.RateLimits"
                Icon="@Icons.Material.Filled.Speed">Rate Limits</MudNavLink>
    <MudNavLink Href="@NavConstants.Storage"
                Icon="@Icons.Material.Filled.Storage">Storage</MudNavLink>
    <MudNavLink Href="@NavConstants.Security"
                Icon="@Icons.Material.Filled.Lock">Security &amp; ACL</MudNavLink>
    <MudNavLink Href="@NavConstants.Encryption"
                Icon="@Icons.Material.Filled.EnhancedEncryption">Encryption</MudNavLink>
</MudNavGroup>
```

---

### 6.8 — TOOLS group (collapsed by default)

```razor
<MudNavGroup Title="Tools"
             Icon="@Icons.Material.Filled.Build"
             Expanded="false"
             Class="beep-nav-group">
    <MudNavLink Href="@NavConstants.ToolsMigration"
                Icon="@Icons.Material.Filled.SyncAlt">Kafka Migration</MudNavLink>
    <MudNavLink Href="@NavConstants.ToolsDiagnostics"
                Icon="@Icons.Material.Filled.BugReport">Diagnostics</MudNavLink>
    <MudNavLink Href="@NavConstants.ToolsImportExport"
                Icon="@Icons.Material.Filled.SwapHoriz">Import / Export</MudNavLink>
</MudNavGroup>
```

---

### 6.9 — CSS: add `.beep-nav-group` indent style

**File:** `wwwroot/app.css`

Add a rule so nested `MudNavLink` items inside a group have consistent left-padding:

```css
/* Nav group child indent */
.beep-nav-group .mud-nav-link {
    padding-left: 2.25rem !important;
}
```

---

### 6.10 — Build + visual review

`dotnet build` → 0 errors. Load `/dashboard` and confirm:
- STREAMS and MONITORING are expanded
- RELIABILITY, PLATFORM, CLUSTER, ADMIN, TOOLS are collapsed
- Clicking a collapsed group expands it
- Navigating to a route inside a collapsed group expands that group automatically (MudBlazor default behavior)

---

## Acceptance Criteria

- [ ] Nav sidebar shows ≤10 items on first render (2 flat + 2 expanded groups × ~3 items each)
- [ ] All 24 original links still exist — none removed, only regrouped
- [ ] No `NavConstants` values changed
- [ ] Build: 0 errors
