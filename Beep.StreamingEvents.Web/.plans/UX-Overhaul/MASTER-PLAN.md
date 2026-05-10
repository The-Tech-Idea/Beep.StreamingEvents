# Web & Tools — Beginner/Advanced Dual Interface Plan

> **Project**: `Beep.StreamingEvents.Web` + `Beep.StreamingEvents.Tools`  
> **Goal**: Transform the existing advanced-only admin UI into a **dual-mode interface** with a **Beginner Mode** (wizard-driven, guided, friendly) and an **Advanced Mode** (full-featured, direct access, power-user), with seamless switching and an "Advanced Options" toggle available in every wizard.  
> **Date**: 2026-05-02  
> **Status**: Planning

---

## 1. Current State Assessment

### What Exists Today
The Web project already has a **complete, production-grade admin UI** (24 phases, all complete) built with:
- **Blazor Server** + **MudBlazor** component library
- **Fluxor** state management
- **SignalR** real-time updates
- **~130 core admin operations** via `IStreamingAdminService`
- **26+ pages** covering: Dashboard, Topics, Messages, Consumer Groups, Schema Registry, DLQ, Sagas, Outbox, Metrics, Observability, Alerts, Tenants, Storage, Security, Connectors, Geo-Replication, KV/Object Store, Rate Limits, BeepQL, Functions, Encryption, Cluster Config
- **First-run setup wizard** (4 steps)
- **90+ razor components** (pages, shared components, charts, dialogs)

The Tools project contains:
- **KafkaMigrationAssistant** — framework for migrating from Apache Kafka (placeholder for actual Kafka client)

### What's Missing for Beginners
| Gap | Impact |
|-----|--------|
| No beginner-friendly interface | Non-technical users face walls of configuration |
| No guided wizards for core tasks | Users must know every setting before creating topics, consumers, etc. |
| No explanations of streaming concepts | Terms like "partition", "ISR", "consumer group lag" are unexplained |
| No "getting started" flow after setup wizard | Users land on a complex dashboard with no guidance |
| No mode toggle | Cannot switch between simplified and full views |
| No inline help or contextual tooltips | No guidance on what settings mean |
| No templates or presets | Every configuration starts from scratch |
| No demo/sandbox mode | Cannot safely explore without risking production data |
| Tools project has no UI | Kafka migration and other tools are code-only, no web interface |

---

## 2. Design Philosophy

### Beginner Mode Principles
1. **Guided over freeform** — wizards with clear steps, not sprawling forms
2. **Explain over assume** — every term gets a tooltip or inline explanation
3. **Sensible defaults** — 90% of users should never need to change defaults
4. **Progressive disclosure** — "Advanced Options" toggle reveals hidden complexity
5. **Safe by default** — destructive actions require extra confirmation
6. **Visual over textual** — diagrams, icons, and charts before tables and JSON
7. **Feedback-rich** — clear success/error messages, not silent failures

### Advanced Mode Principles
1. **Direct access** — no wizard overhead, straight to the API
2. **Full configuration** — every setting visible and editable
3. **Batch operations** — bulk create, bulk delete, bulk configure
4. **Raw data access** — JSON view, raw metrics, diagnostic endpoints
5. **Keyboard-driven** — shortcuts, command palette, quick actions
6. **Power tools** — BeepQL console, export/import, scripts

### Mode Switching
- **Global toggle** in the header: "Beginner" / "Advanced" switch
- **Per-wizard "Advanced Options"** button always visible in Beginner mode
- **State persists** in user profile / local storage
- **URL-compatible** — `?mode=advanced` override

---

## 3. Phase Overview

| Phase | Document | Scope | Duration |
|-------|----------|-------|----------|
| **A** | [Phase-A-UXArchitecture.md](Phase-A-UXArchitecture.md) | UI mode system, theme, layout, navigation, state | 3-4 days |
| **B** | [Phase-B-BeginnerDashboard.md](Phase-B-BeginnerDashboard.md) | Beginner home dashboard with guided onboarding | 3-4 days |
| **C** | [Phase-C-CoreWizards.md](Phase-C-CoreWizards.md) | Topic, Consumer Group, Message Producer wizards | 5-7 days |
| **D** | [Phase-D-ReliabilityWizards.md](Phase-D-ReliabilityWizards.md) | DLQ, Saga, Outbox, Schema wizards | 4-5 days |
| **E** | [Phase-E-PlatformWizards.md](Phase-E-PlatformWizards.md) | Connector, Function, BeepQL, Geo-Replication wizards | 5-7 days |
| **F** | [Phase-F-ToolsUI.md](Phase-F-ToolsUI.md) | Tools project web UI: Migration Assistant, Diagnostics, Import/Export | 4-5 days |
| **G** | [Phase-G-AdvancedEnhancements.md](Phase-G-AdvancedEnhancements.md) | Command palette, JSON editor, batch ops, keyboard shortcuts | 3-4 days |
| **H** | [Phase-H-PolishAndTesting.md](Phase-H-PolishAndTesting.md) | Responsive, accessibility, demo mode, E2E tests | 4-5 days |

**Total Estimated Effort**: 31-41 days

---

## 4. Phase Dependencies

```
Phase A (UX Architecture)
    ├── Phase B (Beginner Dashboard)
    │       └── Phase C (Core Wizards)
    │               ├── Phase D (Reliability Wizards)
    │               └── Phase E (Platform Wizards)
    │                       └── Phase F (Tools UI)
    └── Phase G (Advanced Enhancements)
            └── Phase H (Polish & Testing)

Parallel tracks after Phase A:
  Track 1: B → C → D → E → F → H
  Track 2: G → H
```

---

## 4.1 Information Architecture Deliverables

The UX overhaul now has a dedicated information-architecture layer that should be treated as the canonical reference before more menu or page rewrites land.

| Document | Purpose | Status |
|----------|---------|--------|
| [IA-Page-Hierarchy.md](IA-Page-Hierarchy.md) | Canonical parent-child page tree for beginner and advanced modes | Drafted |
| [IA-User-Journeys.md](IA-User-Journeys.md) | Beginner, operator, admin, and first-run user flows | Drafted |
| [IA-Navigation-Map.md](IA-Navigation-Map.md) | Target side-menu model, breadcrumbs, landing-page ownership, and implementation order | Drafted |

These deliverables formalize the workflow-centered structure that was only implied in the earlier plan. They are especially important for clarifying:

- Cluster and Nodes as an explicit parent-child family
- Monitoring and Alerts as one operational hub
- Governance / Admin Workspace as the shared parent for tenants, quotas, storage, security, and encryption
- Beginner-to-advanced handoff paths

---

## 5. Architecture Changes

### New Components to Create

| Component | Purpose | Mode |
|-----------|---------|------|
| `UIModeProvider` | Global mode state (Beginner/Advanced), persistence | Both |
| `ModeToggle.razor` | Header switch between modes | Both |
| `BeginnerLayout.razor` | Simplified layout with bigger cards, more whitespace | Beginner |
| `BeginnerNavMenu.razor` | Simplified nav with fewer items, grouped by task | Beginner |
| `WizardBase.razor` | Reusable wizard shell (step indicator, navigation, validation) | Beginner |
| `WizardStep.razor` | Individual wizard step with validation and "Advanced Options" | Beginner |
| `AdvancedOptionsToggle.razor` | Collapsible advanced settings panel | Beginner |
| `HelpTooltip.razor` | Icon + popover explanation for technical terms | Beginner |
| `ConceptCard.razor` | Explains streaming concepts (partition, consumer group, etc.) | Beginner |
| `TaskCard.razor` | "What do you want to do?" action cards on dashboard | Beginner |
| `QuickActionCard.razor` | One-click common actions in Beginner mode | Beginner |
| `DemoModeBanner.razor` | Visual indicator when in demo/sandbox mode | Both |
| `CommandPalette.razor` | Keyboard-driven quick search/actions | Advanced |
| `JsonEditor.razor` | Raw JSON configuration editor | Advanced |
| `BatchActionToolbar.razor` | Multi-select + bulk operations | Advanced |
| `DiagnosticPanel.razor` | System diagnostics, raw metrics, logs | Advanced |

### New Services

| Service | Purpose |
|---------|---------|
| `IUIModeService` | Manages mode state, persistence, URL override |
| `IWizardNavigationService` | Tracks wizard progress, validates steps, manages history |
| `IHelpContentService` | Provides tooltips, concept explanations, doc links |
| `ITemplateService` | Provides configuration templates/presets |
| `IDemoModeService` | Manages demo/sandbox data, isolation |
| `IToolsService` | Wraps Tools project operations (migration, diagnostics) |

### New Fluxor State Slices

| Slice | State | Actions | Effects |
|-------|-------|---------|---------|
| `UIMode` | `UIModeState` (CurrentMode, Persisted) | `SetModeAction`, `LoadModeAction` | Save to localStorage |
| `Wizard` | `WizardState` (ActiveWizard, CurrentStep, StepData) | `StartWizardAction`, `NextStepAction`, `PrevStepAction`, `CompleteWizardAction` | Validate steps |
| `Help` | `HelpState` (VisibleTooltips, PinnedConcepts) | `ShowHelpAction`, `DismissHelpAction` | None |
| `Demo` | `DemoModeState` (IsActive, DemoDataLoaded) | `EnableDemoAction`, `DisableDemoAction`, `LoadDemoDataAction` | Generate demo data |
| `Tools` | `ToolsState` (MigrationStatus, DiagnosticsResult) | `StartMigrationAction`, `RunDiagnosticsAction` | Call Tools API |

### API Endpoints to Add

| Endpoint | Purpose | Project |
|----------|---------|---------|
| `POST /api/v1/tools/migration/analyze` | Analyze Kafka cluster | ApiService |
| `POST /api/v1/tools/migration/plan` | Generate migration plan | ApiService |
| `POST /api/v1/tools/migration/execute` | Execute migration | ApiService |
| `GET /api/v1/tools/migration/status` | Migration progress | ApiService |
| `GET /api/v1/tools/diagnostics` | Run system diagnostics | ApiService |
| `POST /api/v1/tools/export` | Export cluster config/data | ApiService |
| `POST /api/v1/tools/import` | Import cluster config/data | ApiService |
| `GET /api/v1/templates` | List available templates | ApiService |
| `POST /api/v1/demo/load` | Load demo data | ApiService |
| `GET /api/v1/ui/mode` | Get user UI mode preference | ApiService |
| `POST /api/v1/ui/mode` | Set user UI mode preference | ApiService |

---

## 6. Navigation Restructuring

### Beginner Mode Navigation
```
🏠  Home
    Overview (simplified — health, key metrics, quick actions)
    Getting Started (guided tour, tutorials)

📋  Create & Send
    Create a Topic (wizard)
    View My Topics (simplified list)
    Send a Message (wizard)
    Schemas (simplified registry view)

👥  Consume
    Create a Consumer (wizard)
    View My Consumers (simplified list)

🛡️  Fix Problems
    Reliability Home
    Dead Letter Queue (simplified browser + one-click retry)
    Saga Status (visual timeline)
    Outbox (delivery backlog)

🧩  Build Workflows
    Platform Home
    Create Connector
    Deploy Function
    BeepQL Console

⚙️  Settings
    My Profile
    Demo Mode On/Off
    Switch to Advanced Mode
```

### Advanced Mode Navigation (existing, enhanced)
```
🏠  DASHBOARD
    Overview (full dashboard)
    Topology (quick operational link)

📋  STREAMS
    Topics (list, create, detail, bulk actions)
    Messages (browse, produce, live tail, JSON view)
    Consumer Groups (list, detail, reset offsets, lag charts)
    Schema Registry (list, register, diff, compatibility)

🖧  CLUSTER & NODES
    Cluster Overview / Topology
    Nodes (list, add, inspect, lifecycle)
    Cluster Config
    Local Runtime
    Services

🛡️  RELIABILITY
    Dead Letter Queue (browser, replay, purge, bulk)
    Sagas (tracker, compensate, timeout config)
    Outbox (monitor, retry, config)

📊  MONITORING & ALERTS
    Metrics (time-series, trends, export)
    Observability (real-time, traces, capabilities)
    Alert Rules (create, manage, mute, history)

🔧  PLATFORM & EXTENSIONS
    Connectors (source/sink, configure, health)
    Functions (deploy, manage, logs)
    BeepQL Console (query, explain, continuous)
    Geo-Replication (clusters, policies, failover)
    KV / Object Store (buckets, objects, search)

⚙️  GOVERNANCE / ADMIN WORKSPACE
    Tenants (CRUD, quotas, migration)
    Rate Limits & Quotas (configure, monitor)
    Storage (providers, migration, backup/restore)
    Security & ACL (users, roles, keys, audit)
    Encryption Keys (generate, rotate)

🧰  TOOLS & MIGRATION
    Migration Assistant (analyze, plan, execute)
    Diagnostics (system health, performance)
    Import / Export (config, data)
```

Note:
- Dashboard may still expose topology as a quick link, but the canonical ownership for topology, nodes, cluster config, runtime, and services is Cluster and Nodes.
- The navigation rewrite should follow [IA-Page-Hierarchy.md](IA-Page-Hierarchy.md), [IA-User-Journeys.md](IA-User-Journeys.md), and [IA-Navigation-Map.md](IA-Navigation-Map.md).

---

## 7. Wizard System Design

### Wizard Architecture
Every wizard follows this pattern:

```
┌─────────────────────────────────────────────┐
│  Wizard Title                         [✕]   │
├─────────────────────────────────────────────┤
│  Step 1 of 4: Step Title                    │
│  ████████░░░░░░░░░░░░░░░░                  │
├─────────────────────────────────────────────┤
│                                             │
│  ┌───────────────────────────────────────┐ │
│  │  HelpTooltip: "What is a topic?"       │ │
│  │  A topic is a named channel where     │ │
│  │  messages are published...            │ │
│  └───────────────────────────────────────┘ │
│                                             │
│  [Form fields with sensible defaults]       │
│                                             │
│  ┌───────────────────────────────────────┐ │
│  │  ▶ Advanced Options                   │ │
│  │  ┌─────────────────────────────────┐ │ │
│  │  │  [Advanced form fields]         │ │ │
│  │  └─────────────────────────────────┘ │ │
│  └───────────────────────────────────────┘ │
│                                             │
├─────────────────────────────────────────────┤
│  [← Back]              [Next →] [Cancel]   │
└─────────────────────────────────────────────┘
```

### Standard Wizard Steps Template
| Step | Purpose | Always Shows | Advanced Options |
|------|---------|--------------|------------------|
| 1 | Purpose & Naming | Name, description, purpose selector | Namespace prefix |
| 2 | Basic Configuration | Key settings (partitions, retention) | All fine-tuning settings |
| 3 | Security & Access | Auth mode, basic ACL | Full RBAC, tenant isolation |
| 4 | Review & Create | Summary, validation, create button | JSON config preview |

### Wizard Validation Rules
- Each step validates independently before allowing "Next"
- Real-time validation feedback (green checkmark / red error)
- "Next" button disabled until current step is valid
- "Advanced Options" fields are optional — don't block progress
- Final review shows all settings including advanced ones
- "Create" button shows loading spinner + confirmation

---

## 8. Template System

### Pre-built Templates
| Template | Category | Description |
|----------|----------|-------------|
| **Simple Event Topic** | Topic | Single partition, 7-day retention, no schema |
| **Order Processing Topic** | Topic | 4 partitions, schema validation, DLQ enabled |
| **IoT Data Stream** | Topic | 8 partitions, 30-day retention, high throughput |
| **Notification Topic** | Topic | 2 partitions, FIFO ordering, 1-day retention |
| **Simple Consumer** | Consumer | Auto-offset reset, process all partitions |
| **Order Consumer** | Consumer | Specific partition assignment, exactly-once |
| **File Source Connector** | Connector | Read file → publish to topic |
| **Database Sink Connector** | Connector | Topic → write to database |
| **Filter Function** | Function | Filter messages by field value |
| **Transform Function** | Function | Transform message format |

### Template Structure
```csharp
public record ConfigurationTemplate
{
    public string Id { get; init; }
    public string Name { get; init; }
    public string Category { get; init; } // "topic", "consumer", "connector", "function"
    public string Description { get; init; }
    public string Difficulty { get; init; } // "beginner", "intermediate", "advanced"
    public Dictionary<string, object> Defaults { get; init; }
    public List<string> RequiredCapabilities { get; init; }
}
```

---

## 9. Help & Onboarding System

### Inline Help Types
| Type | Trigger | Display |
|------|---------|---------|
| **HelpTooltip** | Hover/click on ⓘ icon | Popover with explanation + link |
| **ConceptCard** | First visit to a section | Expandable card explaining the concept |
| **InlineHint** | Always visible under label | Short text hint under form field |
| **SidePanel** | Click "Need Help?" button | Slide-out panel with full documentation |
| **TourOverlay** | First use of a wizard | Step-by-step guided tour |

### Help Content Structure
```csharp
public record HelpContent
{
    public string Key { get; init; }       // "topic.partitions"
    public string Title { get; init; }     // "What are partitions?"
    public string Summary { get; init; }   // Short explanation (tooltip)
    public string Detail { get; init; }    // Full explanation (side panel)
    public string? DocUrl { get; init; }   // Link to documentation
    public string? VideoUrl { get; init; } // Link to tutorial video
}
```

---

## 10. Demo Mode

### Purpose
Allow beginners to explore the UI without affecting production data.

### Features
- **Sandbox isolation** — demo data in separate namespace
- **Pre-loaded scenarios** — e-commerce orders, IoT sensors, user activity
- **Safe operations** — all mutations apply to demo data only
- **Visual indicator** — banner showing "Demo Mode — changes are not real"
- **Reset button** — restore demo data to initial state
- **Exit to production** — switch to real data with confirmation

### Demo Data Generation
```csharp
public interface IDemoDataService
{
    Task LoadDemoScenarioAsync(string scenario, CancellationToken ct);
    Task ResetDemoAsync(CancellationToken ct);
    Task ClearDemoAsync(CancellationToken ct);
    bool IsDemoMode { get; }
}
```

---

## 11. Tools Project Web UI

### Migration Assistant UI
A wizard-driven interface for the existing `KafkaMigrationAssistant`:

```
┌─────────────────────────────────────────────┐
│  Kafka Migration Assistant                  │
├─────────────────────────────────────────────┤
│                                             │
│  Step 1: Connect to Kafka                   │
│  ├── Bootstrap servers                      │
│  ├── Authentication (SASL/SSL)              │
│  └── Test Connection button                 │
│                                             │
│  Step 2: Analyze Cluster                    │
│  ├── Topics to migrate (checkbox list)      │
│  ├── Consumer groups to migrate             │
│  └── Analyze button                         │
│                                             │
│  Step 3: Review Migration Plan              │
│  ├── Summary: X topics, Y consumer groups   │
│  ├── Topic-by-topic plan                    │
│  ├── Estimated time & data size             │
│  └── Edit plan (advanced)                   │
│                                             │
│  Step 4: Execute Migration                  │
│  ├── Dry run option                         │
│  ├── Progress bar with ETA                  │
│  ├── Live log feed                          │
│  └── Rollback option                        │
│                                             │
├─────────────────────────────────────────────┤
│  [← Back]              [Next →] [Cancel]   │
└─────────────────────────────────────────────┘
```

### Diagnostics UI
- System health checks (disk, memory, network)
- Performance benchmarks (publish/consume latency)
- Configuration audit (security, storage, replication)
- Report generation with recommendations

### Import/Export UI
- Export cluster configuration (JSON)
- Export topic data (JSON/CSV)
- Import configuration (with validation)
- Import data (with conflict resolution)

---

## 12. Advanced Mode Enhancements

### Command Palette
- **Trigger**: `Ctrl+K` / `Cmd+K`
- **Search**: Pages, actions, topics, settings
- **Recent**: Last 5 used actions
- **Keyboard navigation**: Arrow keys + Enter

### JSON Editor
- Syntax highlighting (CodeMirror/Monaco)
- Schema validation
- Auto-complete for known configuration keys
- Diff view for config changes
- Import/export JSON

### Batch Operations
- Multi-select tables with checkboxes
- Bulk actions toolbar (delete, modify, export)
- Batch confirmation dialog
- Progress tracking for batch operations

### Keyboard Shortcuts
| Shortcut | Action |
|----------|--------|
| `Ctrl+K` | Open command palette |
| `Ctrl+N` | New topic |
| `Ctrl+F` | Search/filter current view |
| `Ctrl+R` | Refresh data |
| `Ctrl+E` | Export current view |
| `?` | Show keyboard shortcuts |
| `G` then `D` | Go to Dashboard |
| `G` then `T` | Go to Topics |
| `G` then `C` | Go to Consumers |

---

## 13. File Structure (New)

```
Beep.StreamingEvents.Web.Web/
├── Components/
│   ├── Pages/
│   │   ├── Beginner/                          ← NEW
│   │   │   ├── Home/
│   │   │   │   ├── BeginnerHome.razor
│   │   │   │   └── BeginnerHome.razor.cs
│   │   │   ├── GettingStarted/
│   │   │   │   ├── GettingStarted.razor
│   │   │   │   └── GettingStarted.razor.cs
│   │   │   ├── MyStreams/
│   │   │   │   ├── MyTopicsList.razor
│   │   │   │   └── MyTopicsList.razor.cs
│   │   │   └── MyConsumers/
│   │   │       ├── MyConsumersList.razor
│   │   │       └── MyConsumersList.razor.cs
│   │   ├── Tools/                             ← NEW
│   │   │   ├── MigrationAssistant.razor
│   │   │   ├── MigrationAssistant.razor.cs
│   │   │   ├── DiagnosticsPage.razor
│   │   │   ├── DiagnosticsPage.razor.cs
│   │   │   ├── ImportExportPage.razor
│   │   │   └── ImportExportPage.razor.cs
│   │   └── Advanced/                          ← Enhanced existing pages
│   │       └── (existing pages with command palette, batch ops)
│   ├── Shared/
│   │   ├── Mode/                              ← NEW
│   │   │   ├── ModeToggle.razor
│   │   │   ├── UIModeProvider.razor
│   │   │   └── DemoModeBanner.razor
│   │   ├── Wizard/                            ← NEW
│   │   │   ├── WizardBase.razor
│   │   │   ├── WizardStep.razor
│   │   │   ├── StepIndicator.razor
│   │   │   └── WizardReviewSummary.razor
│   │   ├── Help/                              ← NEW
│   │   │   ├── HelpTooltip.razor
│   │   │   ├── ConceptCard.razor
│   │   │   ├── InlineHint.razor
│   │   │   └── HelpSidePanel.razor
│   │   ├── Templates/                         ← NEW
│   │   │   ├── TemplatePicker.razor
│   │   │   └── TemplateCard.razor
│   │   ├── Advanced/                          ← NEW
│   │   │   ├── CommandPalette.razor
│   │   │   ├── JsonEditor.razor
│   │   │   ├── BatchActionToolbar.razor
│   │   │   └── DiagnosticPanel.razor
│   │   └── Actions/                           ← NEW
│   │       ├── TaskCard.razor
│   │       ├── QuickActionCard.razor
│   │       └── AdvancedOptionsToggle.razor
│   ├── Layout/
│   │   ├── BeginnerLayout.razor               ← NEW
│   │   ├── BeginnerNavMenu.razor              ← NEW
│   │   └── (existing layouts enhanced)
│   └── Wizards/                               ← NEW
│       ├── Topics/
│       │   ├── CreateTopicWizard.razor
│       │   ├── Steps/
│       │   │   ├── TopicPurposeStep.razor
│       │   │   ├── TopicConfigStep.razor
│       │   │   ├── TopicSecurityStep.razor
│       │   │   └── TopicReviewStep.razor
│       ├── Consumers/
│       │   ├── CreateConsumerWizard.razor
│       │   └── Steps/
│       ├── Messages/
│       │   ├── SendMessageWizard.razor
│       │   └── Steps/
│       ├── Reliability/
│       │   ├── RetryDlqWizard.razor
│       │   ├── CreateSagaWizard.razor
│       │   └── Steps/
│       ├── Platform/
│       │   ├── CreateConnectorWizard.razor
│       │   ├── DeployFunctionWizard.razor
│       │   └── Steps/
│       └── Tools/
│           ├── KafkaMigrationWizard.razor
│           └── Steps/
├── Store/
│   ├── UIMode/                                ← NEW
│   │   ├── UIModeState.cs
│   │   ├── UIModeActions.cs
│   │   ├── UIModeReducers.cs
│   │   └── UIModeEffects.cs
│   ├── Wizard/                                ← NEW
│   │   ├── WizardState.cs
│   │   ├── WizardActions.cs
│   │   ├── WizardReducers.cs
│   │   └── WizardEffects.cs
│   ├── Help/                                  ← NEW
│   │   ├── HelpState.cs
│   │   ├── HelpActions.cs
│   │   └── HelpReducers.cs
│   ├── Demo/                                  ← NEW
│   │   ├── DemoModeState.cs
│   │   ├── DemoModeActions.cs
│   │   ├── DemoModeReducers.cs
│   │   └── DemoModeEffects.cs
│   └── Tools/                                 ← NEW
│       ├── ToolsState.cs
│       ├── ToolsActions.cs
│       ├── ToolsReducers.cs
│       └── ToolsEffects.cs
├── Services/
│   ├── UIModeService.cs                       ← NEW
│   ├── WizardNavigationService.cs             ← NEW
│   ├── HelpContentService.cs                  ← NEW
│   ├── TemplateService.cs                     ← NEW
│   ├── DemoModeService.cs                     ← NEW
│   └── ToolsService.cs                        ← NEW
├── Data/
│   ├── HelpContent/                           ← NEW
│   │   └── help-content.json
│   └── Templates/                             ← NEW
│       └── templates.json

Beep.StreamingEvents.Web.ApiService/
├── Endpoints/
│   ├── ToolsEndpoints.cs                      ← NEW
│   └── UIModeEndpoints.cs                     ← NEW

Beep.StreamingEvents.Tools/
├── KafkaMigrationAssistant.cs                 ← Existing (enhance)
├── DiagnosticsService.cs                      ← NEW
├── ImportExportService.cs                     ← NEW
└── ToolsContracts/                            ← NEW
    ├── MigrationDtos.cs
    ├── DiagnosticsDtos.cs
    └── ImportExportDtos.cs
```

---

## 14. Success Criteria

| Metric | Target |
|--------|--------|
| Beginner creates first topic in < 2 minutes | ✅ |
| Beginner understands partitions after tooltip | ✅ |
| All wizards have "Advanced Options" toggle | ✅ |
| Mode toggle persists across sessions | ✅ |
| Demo mode isolates all operations | ✅ |
| Migration wizard completes end-to-end | ✅ |
| Command palette covers 80% of actions | ✅ |
| Keyboard shortcuts documented and functional | ✅ |
| All pages responsive down to 768px | ✅ |
| WCAG 2.1 AA compliance | ✅ |

---

## 15. Risk Assessment

| Risk | Impact | Probability | Mitigation |
|------|--------|-------------|------------|
| Wizard complexity creeps into simple flows | High | Medium | Strict step limits, user testing |
| Mode switching breaks existing state | Medium | Low | Isolate mode state, thorough testing |
| Template system becomes maintenance burden | Medium | Medium | JSON-driven, community-contributed |
| Demo mode leaks into production data | Critical | Low | Strict namespace isolation, audit logging |
| Tools API requires Confluent.Kafka dependency | High | High | Keep as optional, document requirement |
| Scope creep from too many wizards | High | High | Phase-gated delivery, prioritize core wizards first |

---

*Last updated: 2026-05-02*
