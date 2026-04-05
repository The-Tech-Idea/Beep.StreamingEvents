# Phase 16 — Final Polish

> **Goal**: Production-readiness sweep — error pages, loading skeletons, responsive layout, accessibility (a11y),
> keyboard navigation, empty states, global error boundary, toast notification system, print styles, and
> final performance optimizations.  
> **Reference**: Material Design 3 / MudBlazor accessibility patterns / WCAG 2.1 AA.  
> **Depends on**: All previous phases complete (Phase 00–15 + Phase 17–23).

---

## R3 Alignment Notes

> **INotificationService** — Already defined in `Web.Contracts`. The implementation
> `NotificationService.cs` stays in Web.Web as before, but the interface import
> comes from Contracts.
>
> **Scope expanded** — Final polish now covers 24 phases (00–23) instead of 17.
> New domain pages (Connectors, GeoReplication, KvObjectStore, Functions, etc.)
> need empty states, skeletons, and a11y treatment.
>
> **No CQRS cleanup** — No command/query handlers to audit; endpoints call admin service.

---

## TODO Checklist

### 16-A — Global Error Boundary

**Folder**: `Components/Shared/Errors/`

#### `GlobalErrorBoundary.razor`
- [ ] Wraps `@Body` in `MainLayout.razor`
- [ ] Inherits from `ErrorBoundary` (Blazor built-in)
- [ ] Renders `ErrorFallback` component in `ChildContent` error state
- [ ] Resets boundary on navigation (`NavigationManager.LocationChanged`)
- [ ] One class, one file

#### `GlobalErrorBoundary.razor.cs`
- [ ] Inject `ILogger<GlobalErrorBoundary>`, `NavigationManager`
- [ ] Override `OnErrorAsync(Exception ex)` — log exception with context
- [ ] Subscribe to `NavigationManager.LocationChanged` → call `Recover()`

#### `ErrorFallback.razor`
- [ ] Full-page friendly error screen
- [ ] "Something went wrong" heading with MudBlazor icon
- [ ] Error code / message (dev mode only)
- [ ] `[Try Again]` button → calls parent `Recover()`
- [ ] `[Go Home]` button → `NavigationManager.NavigateTo("/")`

#### `ErrorFallback.razor.cs`
- [ ] `[Parameter] public Exception? Exception { get; set; }`
- [ ] `bool IsDevelopment` from `IWebHostEnvironment`

---

### 16-B — Loading Skeletons

**Folder**: `Components/Shared/Skeletons/`

#### `TableSkeleton.razor`
- [ ] `[Parameter] public int Rows { get; set; } = 5`
- [ ] `[Parameter] public int Columns { get; set; } = 4`
- [ ] Renders `MudSkeleton` rows × columns grid
- [ ] Matches the visual width of actual table columns

#### `CardGridSkeleton.razor`
- [ ] `[Parameter] public int Cards { get; set; } = 6`
- [ ] Renders N `MudSkeleton` cards in feature-grid layout

#### `DetailPageSkeleton.razor`
- [ ] Header skeleton (wide bar)
- [ ] Three paragraph skeletons
- [ ] One code block skeleton

**Usage pattern in all page code-behinds:**
- [ ] Wrap content in `@if (IsLoading) { <TableSkeleton /> } else { ... actual table ... }`
- [ ] `IsLoading` bound to `State.Value.IsLoading`

---

### 16-C — Empty State Components

**Folder**: `Components/Shared/EmptyStates/`

#### `EmptyState.razor`
- [ ] `[Parameter] public string Icon { get; set; } = "bi-inbox"` (Bootstrap Icon)
- [ ] `[Parameter] public string Title { get; set; } = "No items found"`
- [ ] `[Parameter] public string? Subtitle { get; set; }`
- [ ] `[Parameter] public RenderFragment? ActionContent { get; set; }`
- [ ] Centered layout with large icon, heading, optional action slot

#### Topic-specific empty states (use `EmptyState` with different params):
- [ ] `NoTopicsEmptyState.razor` — "No topics yet" + Create Topic button slot
- [ ] `NoDlqMessagesEmptyState.razor` — "Dead-letter queue is empty" (positive tone)
- [ ] `NoAuditLogsEmptyState.razor` — "No audit events recorded yet"
- [ ] `NoSchemasEmptyState.razor` — "No schemas registered"
- [ ] Each is a thin wrapper around `EmptyState` with preset params

---

### 16-D — Toast / Notification System

**Folder**: `Components/Shared/Notifications/`

#### `NotificationService.cs`
- [ ] Implements `INotificationService` (interface from `Web.Contracts`)
- [ ] Wraps `MudBlazor.ISnackbar`
- [ ] `ShowSuccess(string message, string? detail = null)`
- [ ] `ShowError(string message, string? detail = null)`
- [ ] `ShowWarning(string message)`
- [ ] `ShowInfo(string message)`
- [ ] All methods non-async (Snackbar is sync)
- [ ] Registered as `Scoped` in DI

#### `INotificationService.cs`
> **R3 change**: Interface already in `Web.Contracts`. Remove this file;
> import from `Beep.StreamingEvents.Web.Contracts.INotificationService`.

**Integration points** — call from Fluxor Effects on success/failure:
- [ ] `CreateTopicEffect` success → `ShowSuccess("Topic created")`
- [ ] `DeleteTopicEffect` success → `ShowSuccess("Topic deleted")`
- [ ] Any `FailureAction` → `ShowError(action.Error)`
- [ ] Add `INotificationService` injection to all Effect classes that perform write operations

---

### 16-E — Confirmation Dialog Component

**Folder**: `Components/Shared/Dialogs/`

#### `ConfirmDialog.razor`
- [ ] `MudDialog` wrapper
- [ ] `[Parameter] public string Title { get; set; } = "Confirm"`
- [ ] `[Parameter] public string Message { get; set; } = "Are you sure?"`
- [ ] `[Parameter] public string ConfirmText { get; set; } = "Confirm"`
- [ ] `[Parameter] public Color ConfirmColor { get; set; } = Color.Error`
- [ ] `[Cancel]` / configurable `[Confirm]` buttons

#### `ConfirmDialog.razor.cs`
- [ ] `[CascadingParameter] MudDialogInstance MudDialog { get; set; } = null!`
- [ ] `Confirm()` → `MudDialog.Close(DialogResult.Ok(true))`
- [ ] `Cancel()` → `MudDialog.Cancel()`

**Usage helper** in `IDialogServiceExtensions.cs`:
- [ ] `ConfirmAsync(this IDialogService dialogService, string title, string message, string confirmText = "Delete", Color color = Color.Error) : Task<bool>`

---

### 16-F — Responsive Layout Fixes

**File**: `wwwroot/css/app.css` (or `app.scss`)

- [ ] Navigation sidebar collapses to bottom tab bar on mobile (< 768px)
- [ ] `MudTable` horizontal scroll enabled on mobile
- [ ] `feature-grid` becomes single column on mobile
- [ ] Dialog max-width: `min(90vw, 600px)` on small screens
- [ ] Font sizes: `clamp(0.875rem, 2vw, 1rem)` for body text
- [ ] Touch targets: min 44px height on all interactive elements
- [ ] No horizontal overflow on any page at 375px viewport width

---

### 16-G — Accessibility (WCAG 2.1 AA)

Apply across all pages/components:

- [ ] All `<img>` / icon-only buttons have `aria-label` or `alt` text
- [ ] `MudTable` has `aria-label="[descriptive name]"` on each table
- [ ] All form fields have associated `<label>` or `aria-label`
- [ ] Focus visible on all interactive elements (`:focus-visible` CSS)
- [ ] Color contrast ≥ 4.5:1 for normal text, ≥ 3:1 for large text
- [ ] Status chips include screen-reader text (not only color): e.g., "Active (green)"
- [ ] `aria-live="polite"` on loading state regions and toast container
- [ ] `role="alert"` on error messages
- [ ] Keyboard navigation order matches visual order (`tabindex` only when necessary)
- [ ] All modals trap focus and return focus to trigger on close

#### `AccessibilityExtensions.cs` (helper static class)
- [ ] `GetStatusAriaLabel(string status)` — e.g., `"Active"` → `"Active (green indicator)"`

---

### 16-H — Keyboard Shortcuts

**Folder**: `Services/Input/`

#### `KeyboardShortcutService.cs`
- [ ] Registers global `keydown` listener via `IJSRuntime`
- [ ] Shortcuts:
  - `?` → open keyboard shortcut help dialog
  - `g t` → navigate to Topics
  - `g c` → navigate to Consumer Groups
  - `g n` → navigate to Nodes
  - `g m` → navigate to Observability
  - `/` → focus global search
  - `Escape` → close open dialog

#### `KeyboardHelpDialog.razor`
- [ ] `MudDialog` listing all shortcuts in a table

#### `IKeyboardShortcutService.cs`
- [ ] `RegisterAsync(CancellationToken ct)`
- [ ] `UnregisterAsync()`

---

### 16-I — Page Title & SEO

**Folder**: `Components/Shared/Layout/`

#### `PageTitle.razor`
- [ ] Sets `<title>` via `<Microsoft.AspNetCore.Components.Web.PageTitle>`
- [ ] Format: `"[Page Name] — Beep Streaming Admin"`
- [ ] `[Parameter] public string Title { get; set; } = ""`

Every page `.razor` file:
- [ ] Add `<PageTitle Title="Topic Management" />`

---

### 16-J — Print Styles

**File**: `wwwroot/css/print.css`
- [ ] Hide sidebar, top nav, buttons, and action columns when printing
- [ ] Tables render full width with borders
- [ ] Remove background colors from status chips (use border instead)
- [ ] Add page break hints before major sections
- [ ] Linked from `App.razor` with `media="print"`

---

### 16-K — Performance Optimizations

- [ ] `@key` on all `@foreach` loops in tables and lists
- [ ] `ShouldRender()` override on high-frequency update components (metrics cards, lag badges)
  - Return `false` if value delta < 1% to reduce re-renders
- [ ] `EventTailStream` uses `Virtualize<T>` component for 200+ entries
- [ ] All images / large asset URLs use lazy loading if any are introduced
- [ ] JavaScript interop calls batched where possible
- [ ] Fluxor state slices use `ImmutableList<T>` throughout (no accidental mutations)

---

### 16-L — Final Audit Sweep

#### Code Quality
- [ ] Run `dotnet format` — no warnings
- [ ] All `TODO:` comments resolved or converted to issues
- [ ] No unused `using` directives
- [ ] All `async` methods have `CancellationToken` parameter
- [ ] No `Thread.Sleep` or `Task.Delay` without reason
- [ ] No CQRS artifacts remaining (all endpoints call `IStreamingAdminService` directly)

#### Security Checklist
- [ ] No secrets in source code (use Aspire parameters or User Secrets)
- [ ] All write endpoints require authorization attribute
- [ ] Input validation on all API command handlers (no raw user input to coordinator)
- [ ] CSRF protection via Blazor anti-forgery (enabled by default in Blazor Server)
- [ ] Content Security Policy header configured in middleware

#### Documentation
- [ ] `README.md` updated with full setup instructions, prerequisites, run commands (covering all 24 phases)
- [ ] All public interfaces have XML doc comments
- [ ] `appsettings.json` has comments (`// ...`) for each config section

---

## Verification Criteria

- [ ] Error boundary catches unhandled exceptions and shows friendly fallback
- [ ] All list pages show skeletons during load, never blank pages
- [ ] Empty states appear with correct message when no data exists
- [ ] Success/error snackbars appear for all write operations
- [ ] Confirm dialog used consistently for all destructive actions (delete, revoke, reset)
- [ ] Mobile view (375px) has no horizontal scroll
- [ ] All interactive elements reachable by keyboard Tab navigation
- [ ] Screen reader announces dynamic content changes (aria-live)
- [ ] `Virtualize` prevents DOM overload in event tail with 1000+ entries
- [ ] `dotnet format` produces no warnings
- [ ] `/health` returns 200, Aspire dashboard shows all services green

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Shared/Errors/
    GlobalErrorBoundary.razor / .razor.cs
    ErrorFallback.razor / .razor.cs
  Components/Shared/Skeletons/
    TableSkeleton.razor
    CardGridSkeleton.razor
    DetailPageSkeleton.razor
  Components/Shared/EmptyStates/
    EmptyState.razor
    NoTopicsEmptyState.razor
    NoDlqMessagesEmptyState.razor
    NoAuditLogsEmptyState.razor
    NoSchemasEmptyState.razor
  Components/Shared/Notifications/
    INotificationService.cs
    NotificationService.cs
  Components/Shared/Dialogs/
    ConfirmDialog.razor / .razor.cs
  Components/Shared/Layout/
    PageTitle.razor
  Services/Input/
    IKeyboardShortcutService.cs
    KeyboardShortcutService.cs
  Components/Shared/Input/
    KeyboardHelpDialog.razor
  Helpers/
    AccessibilityExtensions.cs
    IDialogServiceExtensions.cs
  wwwroot/css/
    app.css  (responsive & a11y additions)
    print.css
```

---

*← [Phase 15 — Real-Time SignalR](Phase-15-RealTimeSignalR.md)*

---

## Project Complete Checklist

When all 17 phases (00–16) are implemented and verified:

- [ ] `dotnet build Beep.StreamingEvents.Web.sln` → 0 errors, 0 warnings
- [ ] `dotnet run --project AppHost` → Aspire dashboard, both services healthy
- [ ] Open `https://localhost:17101` → Admin UI loads with cluster overview
- [ ] Create a topic, produce messages, consume via REPL — all round-trips work
- [ ] DLQ, Schema, Tenant pages render with real data from running coordinator
- [ ] Metrics page charts update in real time
- [ ] Auth page saves OIDC config; access denied when logged out
- [ ] Mobile view functional at 375px
- [ ] All checklist items across all 17 phase docs checked off
