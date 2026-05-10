# Phase A — UX Architecture & Mode System

> **Goal**: Establish the dual-mode (Beginner/Advanced) UI architecture, mode switching system, new layouts, navigation, and foundational shared components.  
> **Output**: A running application where users can toggle between Beginner and Advanced modes, each with distinct layouts and navigation.  
> **Depends on**: Existing 24 phases (all complete)  
> **Duration**: 3-4 days

---

## TODO Checklist

### A-0 — Information Architecture & Navigation Mapping

- [x] Create `IA-Page-Hierarchy.md` as the canonical parent-child page tree for beginner and advanced modes
- [x] Create `IA-User-Journeys.md` for beginner, operator, admin, and first-run flows
- [x] Create `IA-Navigation-Map.md` for side-menu grouping, breadcrumbs, and landing-page ownership
- [x] Apply the advanced side-menu rewrite from the IA map
- [x] Apply the beginner side-menu rewrite from the IA map
- [x] Promote `Cluster and Nodes` as an explicit advanced parent group
- [x] Promote `Governance / Admin Workspace` as an explicit advanced parent group
- [x] Add breadcrumb and related-link contracts to child-detail pages
- [ ] Continue aligning parent landing pages so they restate child surfaces and common next steps
  Progress: the advanced Streams overview, Cluster and Nodes overview, Platform & Extensions overview, Governance / Admin Workspace overview, the advanced Reliability overview, the advanced Monitoring & Alerts overview, and the new Tools & Migration overview now follow the landing-page pattern. In the Streams area specifically, `/streams` now behaves as the stream-record list, and selecting a row routes to `/streams/records/{streamName}` where the stream-specific service parent owns the handoff into stream record detail, stream messages, topic-scoped consumer groups, and stream-scoped schema lookup. Topics, Messages, Consumer Groups, Schema Registry, Cluster Topology, Nodes, Cluster Config, Local Runtime, Services, Connectors, Functions, BeepQL Console, Geo-Replication, KV / Object Store, Connector Detail, Function Detail, Tenants, Tenant Detail, Rate Limits and Quotas, Storage, Backup / Restore, Storage Partitions, Security & ACL, Security Users, Security API Keys, Security Audit, Security Auth Config, Encryption, DLQ, Sagas, Outbox, Metrics, Observability, Alert Rules, Diagnostics, Import / Export, and Kafka Migration also now expose explicit parent return paths instead of reading as isolated leaves. Beginner overview pages now name the matching advanced destinations as well: home and guided onboarding route to Monitoring, Build Workflows routes to Platform and Extensions, Fix Problems routes to Reliability, Settings routes to Governance / Admin Workspace, and the secondary reliability overview now routes to `/reliability`. Beginner detail and action pages now preserve domain context too: topics and create-topic route to `/streams/topics`, consumers and create-consumer route to `/streams/consumers`, send-message routes to `/streams/messages`, connector creation routes to `/platform/connectors`, function deployment routes to `/platform/functions`, DLQ and retry-DLQ routes to `/reliability/dlq`, Outbox routes to `/reliability/outbox`, Sagas routes to `/reliability/sagas`, and the beginner query page routes to `/platform/query`. The create-topic, send-message, create-consumer, create-connector, deploy-function, reliability-overview, and retry-DLQ handoffs were also browser-verified end to end after the AppHost rebuild.

### A-1 — New NuGet Packages

#### `Beep.StreamingEvents.Web.Web.csproj`
- [ ] Verify no new packages needed (uses existing MudBlazor, Fluxor, SignalR)
- [ ] Consider `Microsoft.AspNetCore.Components.Web` for keyboard event handling (likely already present)

### A-2 — Core Services

#### `IUIModeService.cs`
```csharp
public enum UIMode { Beginner, Advanced }

public interface IUIModeService
{
    UIMode CurrentMode { get; }
    event EventHandler<UIMode> ModeChanged;
    Task SetModeAsync(UIMode mode, CancellationToken ct = default);
    Task<UIMode> LoadModeAsync(CancellationToken ct = default);
}
```
- [ ] Implement `UIModeService` with:
  - LocalStorage persistence (via `IJSRuntime` + `localStorage`)
  - URL query parameter override (`?mode=advanced`)
  - Event-driven mode changes (for reactive UI updates)
  - Default to `Advanced` (existing behavior) for existing users

#### `IHelpContentService.cs`
```csharp
public record HelpEntry
{
    public string Key { get; init; }
    public string Title { get; init; }
    public string Summary { get; init; }
    public string Detail { get; init; }
    public string? DocUrl { get; init; }
}

public interface IHelpContentService
{
    HelpEntry? GetHelp(string key);
    IEnumerable<HelpEntry> GetHelpForCategory(string category);
}
```
- [ ] Implement `HelpContentService` with:
  - JSON-based help content loading from `Data/HelpContent/help-content.json`
  - Category-based retrieval
  - Caching for performance

#### `ITemplateService.cs`
```csharp
public record ConfigurationTemplate
{
    public string Id { get; init; }
    public string Name { get; init; }
    public string Category { get; init; }
    public string Description { get; init; }
    public string Difficulty { get; init; }
    public Dictionary<string, object> Defaults { get; init; }
}

public interface ITemplateService
{
    IEnumerable<ConfigurationTemplate> GetTemplates(string category);
    ConfigurationTemplate? GetTemplate(string id);
    Task ApplyTemplateAsync(string templateId, Dictionary<string, object> overrides, CancellationToken ct = default);
}
```
- [ ] Implement `TemplateService` with:
  - JSON-based template loading from `Data/Templates/templates.json`
  - Category filtering
  - Template application with override support

#### `IWizardNavigationService.cs`
```csharp
public interface IWizardNavigationService
{
    string? ActiveWizardId { get; }
    int CurrentStep { get; }
    int TotalSteps { get; }
    bool CanProceed { get; }
    bool CanGoBack { get; }
    Task StartWizardAsync(string wizardId, int totalSteps, CancellationToken ct = default);
    Task NextStepAsync(CancellationToken ct = default);
    Task PreviousStepAsync(CancellationToken ct = default);
    Task CompleteWizardAsync(CancellationToken ct = default);
    Task CancelWizardAsync(CancellationToken ct = default);
    Task MarkStepValidAsync(int step, bool isValid, CancellationToken ct = default);
    event EventHandler<WizardStateChangedEventArgs> StateChanged;
}
```
- [ ] Implement `WizardNavigationService` with:
  - Step tracking and validation
  - History management (back navigation)
  - Event-driven state changes

#### `IDemoModeService.cs`
```csharp
public interface IDemoModeService
{
    bool IsDemoMode { get; }
    Task EnableDemoAsync(string scenario = "default", CancellationToken ct = default);
    Task DisableDemoAsync(CancellationToken ct = default);
    Task ResetDemoAsync(CancellationToken ct = default);
}
```
- [ ] Implement `DemoModeService` with:
  - Demo flag in session state
  - Scenario-based demo data loading (calls API)
  - Safe operation isolation

### A-3 — Fluxor State Slices

#### `UIMode` Slice
- [ ] `UIModeState.cs` — `CurrentMode`, `IsLoading`, `PersistedMode`
- [ ] `UIModeActions.cs` — `LoadModeAction`, `LoadModeSuccessAction`, `SetModeAction`
- [ ] `UIModeReducers.cs` — Handle all mode actions
- [ ] `UIModeEffects.cs` — Load mode on app start from localStorage/API

#### `Wizard` Slice
- [ ] `WizardState.cs` — `ActiveWizardId`, `CurrentStep`, `TotalSteps`, `StepValidation`, `IsComplete`
- [ ] `WizardActions.cs` — `StartWizardAction`, `NextStepAction`, `PreviousStepAction`, `CompleteWizardAction`, `CancelWizardAction`, `MarkStepValidAction`
- [ ] `WizardReducers.cs` — Handle all wizard actions
- [ ] `WizardEffects.cs` — Persist wizard state, validate steps

#### `Help` Slice
- [ ] `HelpState.cs` — `DismissedKeys`, `PinnedConcepts`, `VisibleTooltips`
- [ ] `HelpActions.cs` — `DismissHelpAction`, `PinConceptAction`
- [ ] `HelpReducers.cs` — Handle help actions

#### `Demo` Slice
- [ ] `DemoModeState.cs` — `IsActive`, `Scenario`, `DemoDataLoaded`, `IsLoading`
- [ ] `DemoModeActions.cs` — `EnableDemoAction`, `DisableDemoAction`, `LoadDemoDataAction`, `DemoDataLoadedAction`
- [ ] `DemoModeReducers.cs` — Handle demo actions
- [ ] `DemoModeEffects.cs` — Call API to load/reset demo data

### A-4 — Layout Components

#### `BeginnerLayout.razor` + `BeginnerLayout.razor.cs`
- [ ] Simplified layout with:
  - Larger header, bigger typography
  - More whitespace between sections
  - Prominent "Switch to Advanced Mode" link
  - Demo mode banner (when active)
  - Same MudBlazor theme, but with larger spacing

#### `BeginnerNavMenu.razor` + `BeginnerNavMenu.razor.cs`
- [ ] Simplified navigation:
  - Home, Create & Send, Consume, Fix Problems, Build Workflows, Settings
  - Task-oriented labels (not technical terms)
  - Icons for each section
  - "Getting Started" link always visible
- [ ] Active state highlighting
- [ ] Collapsible on mobile

#### `ModeToggle.razor` + `ModeToggle.razor.cs`
- [ ] Toggle switch in header (both layouts)
- [ ] "Beginner" / "Advanced" labels
- [ ] Calls `IUIModeService.SetModeAsync` on change
- [ ] Smooth transition animation
- [ ] Persists mode immediately

#### `DemoModeBanner.razor`
- [ ] Yellow/orange banner at top when demo mode active
- [ ] "Demo Mode — changes are not real" text
- [ ] "Exit Demo" button
- [ ] "Reset Demo Data" button

### A-5 — Shared Components

#### `AdvancedOptionsToggle.razor`
- [ ] Collapsible panel trigger
- [ ] "▶ Advanced Options" label with chevron
- [ ] Smooth expand/collapse animation
- [ ] Used inside every wizard step

#### `HelpTooltip.razor`
- [ ] ⓘ icon next to labels/terms
- [ ] Hover or click shows popover with:
  - Title
  - Summary explanation
  - "Learn more" link
- [ ] Uses `IHelpContentService` for content
- [ ] Dismissible per-session

#### `ConceptCard.razor`
- [ ] Expandable card at top of sections
- [ ] Explains streaming concepts
- [ ] "Don't show again" checkbox
- [ ] Used on first visit to Topics, Consumers, etc.

#### `TaskCard.razor`
- [ ] Action card for dashboard
- [ ] Icon, title, description, action button
- [ ] "Create your first topic", "Send a test message", etc.

#### `QuickActionCard.razor`
- [ ] One-click action card
- [ ] For common tasks: "View Topics", "Check DLQ", "View Metrics"

#### `TemplatePicker.razor`
- [ ] Grid of available templates
- [ ] Filter by category
- [ ] Click applies template and opens relevant wizard

### A-6 — Routing & Navigation Logic

- [ ] Update `App.razor` / `Routes.razor` to support mode-aware routing:
  - `/beginner` → BeginnerLayout
  - `/` (default) → Advanced mode (existing)
  - Route guards: redirect based on mode
- [ ] Update `NavConstants.cs` with beginner routes:
  ```csharp
  public const string BeginnerHome = "/beginner";
  public const string BeginnerGettingStarted = "/beginner/getting-started";
  public const string BeginnerMyTopics = "/beginner/my-topics";
  public const string BeginnerMyConsumers = "/beginner/my-consumers";
  public const string BeginnerReliability = "/beginner/reliability";
  ```
- [ ] Create `ModeAwareRouter.razor` component that renders different layouts based on mode
- [ ] Align the advanced navigation model with the IA docs so parent-child ownership is explicit for Cluster and Nodes, Monitoring and Alerts, Platform and Extensions, Governance / Admin Workspace, and Tools and Migration

### A-7 — Program.cs Updates

- [ ] Register new services:
  ```csharp
  builder.Services.AddScoped<IUIModeService, UIModeService>();
  builder.Services.AddScoped<IHelpContentService, HelpContentService>();
  builder.Services.AddScoped<ITemplateService, TemplateService>();
  builder.Services.AddScoped<IWizardNavigationService, WizardNavigationService>();
  builder.Services.AddScoped<IDemoModeService, DemoModeService>();
  ```
- [ ] Add Fluxor slices to scanner (auto-discovered if in same assembly)

### A-8 — Help Content & Template Data

#### `Data/HelpContent/help-content.json`
- [ ] Create initial help content for:
  - Topic (what it is, partitions, retention)
  - Consumer Group (what it is, offset, lag)
  - Message (key, value, headers)
  - Schema (what it is, compatibility)
  - DLQ (what it is, retry)
  - Saga (what it is, compensation)
  - Connector (source vs sink)
  - Partition (what it is, leader/follower)

#### `Data/Templates/templates.json`
- [ ] Create initial templates:
  - Simple Event Topic
  - Order Processing Topic
  - IoT Data Stream
  - Simple Consumer
  - File Source Connector

### A-9 — API Endpoints

#### `UIModeEndpoints.cs`
- [ ] `GET /api/v1/ui/mode` — Get user mode preference
- [ ] `POST /api/v1/ui/mode` — Set user mode preference

#### `TemplateEndpoints.cs`
- [ ] `GET /api/v1/templates` — List templates
- [ ] `GET /api/v1/templates/{id}` — Get template by ID
- [ ] `GET /api/v1/templates?category={category}` — Filter by category

#### `DemoEndpoints.cs`
- [ ] `POST /api/v1/demo/enable` — Enable demo mode
- [ ] `POST /api/v1/demo/disable` — Disable demo mode
- [ ] `POST /api/v1/demo/reset` — Reset demo data

### A-10 — JavaScript Interop

- [ ] Create `wwwroot/js/uimode.js` for localStorage operations:
  ```javascript
  window.uiModeStorage = {
      get: () => localStorage.getItem('beep-ui-mode'),
      set: (mode) => localStorage.setItem('beep-ui-mode', mode),
      remove: () => localStorage.removeItem('beep-ui-mode')
  };
  ```

---

## Target File List

| File | Project | Action |
|------|---------|--------|
| `Services/UIModeService.cs` | Web.Web | Create |
| `Services/HelpContentService.cs` | Web.Web | Create |
| `Services/TemplateService.cs` | Web.Web | Create |
| `Services/WizardNavigationService.cs` | Web.Web | Create |
| `Services/DemoModeService.cs` | Web.Web | Create |
| `Store/UIMode/UIModeState.cs` | Web.Web | Create |
| `Store/UIMode/UIModeActions.cs` | Web.Web | Create |
| `Store/UIMode/UIModeReducers.cs` | Web.Web | Create |
| `Store/UIMode/UIModeEffects.cs` | Web.Web | Create |
| `Store/Wizard/WizardState.cs` | Web.Web | Create |
| `Store/Wizard/WizardActions.cs` | Web.Web | Create |
| `Store/Wizard/WizardReducers.cs` | Web.Web | Create |
| `Store/Wizard/WizardEffects.cs` | Web.Web | Create |
| `Store/Help/HelpState.cs` | Web.Web | Create |
| `Store/Help/HelpActions.cs` | Web.Web | Create |
| `Store/Help/HelpReducers.cs` | Web.Web | Create |
| `Store/Demo/DemoModeState.cs` | Web.Web | Create |
| `Store/Demo/DemoModeActions.cs` | Web.Web | Create |
| `Store/Demo/DemoModeReducers.cs` | Web.Web | Create |
| `Store/Demo/DemoModeEffects.cs` | Web.Web | Create |
| `Components/Shared/Mode/ModeToggle.razor` | Web.Web | Create |
| `Components/Shared/Mode/UIModeProvider.razor` | Web.Web | Create |
| `Components/Shared/Mode/DemoModeBanner.razor` | Web.Web | Create |
| `Components/Shared/Help/HelpTooltip.razor` | Web.Web | Create |
| `Components/Shared/Help/ConceptCard.razor` | Web.Web | Create |
| `Components/Shared/Actions/TaskCard.razor` | Web.Web | Create |
| `Components/Shared/Actions/QuickActionCard.razor` | Web.Web | Create |
| `Components/Shared/Actions/AdvancedOptionsToggle.razor` | Web.Web | Create |
| `Components/Shared/Templates/TemplatePicker.razor` | Web.Web | Create |
| `Components/Layout/BeginnerLayout.razor` | Web.Web | Create |
| `Components/Layout/BeginnerNavMenu.razor` | Web.Web | Create |
| `Endpoints/UIModeEndpoints.cs` | ApiService | Create |
| `Endpoints/TemplateEndpoints.cs` | ApiService | Create |
| `Endpoints/DemoEndpoints.cs` | ApiService | Create |
| `Data/HelpContent/help-content.json` | Web.Web | Create |
| `Data/Templates/templates.json` | Web.Web | Create |
| `wwwroot/js/uimode.js` | Web.Web | Create |
| `Constants/NavConstants.cs` | Web.Web | Edit — add beginner routes |
| `Program.cs` | Web.Web | Edit — register new services |

---

## Verification Criteria

1. `dotnet build` → 0 errors
2. Navigate to `https://localhost:5001` → Advanced mode (default)
3. Click "Beginner Mode" toggle → BeginnerLayout renders
4. Beginner nav menu shows simplified navigation
5. Help tooltips display on hover/click
6. Mode persists across page refresh (localStorage)
7. `?mode=beginner` URL parameter switches to beginner mode
8. Demo mode banner shows when demo is enabled
9. Template picker displays available templates
10. All Fluxor slices respond correctly to actions

---

*Last updated: 2026-05-02*
