# Phase 7 — UX: Beginner Nav Redesign + Layout Polish

> **Goal:** The Beginner nav becomes genuinely task-based (3 sections, ≤7 links, no advanced concepts). Both layouts become visually comfortable — no dense/micro-font mode. `MainLayout.razor` (dead bare-HTML layout) is retired.

---

## Problem Statement

### Beginner nav is not beginner-friendly

| Problem | Impact |
|---------|--------|
| RELIABILITY section (DLQ, Sagas, Outbox) appears in the Beginner nav | "Dead Letter Queue" and "Saga Workflows" are expert concepts — beginners don't need them on day one |
| PLATFORM section (Connectors, Functions, BeepQL, Schemas) appears in Beginner nav | These are integration/admin features, not first-day tasks |
| "Create a Topic" and "View My Topics" as separate top-level items | Confusing — both belong under a single "My Topics" context |
| No clear CTA to upgrade to Advanced when the user is ready | The mode switch is hidden in the AppBar; users who are ready for more have no in-page prompt |

### Layouts use dense/tiny fonts

| Problem | File | Value |
|---------|------|-------|
| `MudAppBar Dense="true"` compresses the entire header | `AdminLayout.razor` | `Dense="true"` |
| Cluster name font is `.78rem` | `AdminLayout.razor` | `font-size:.78rem` |
| Environment chip font is `.66rem` | `AdminLayout.razor` | `font-size:.66rem` |
| Version text is `Typo.caption` | `AdminLayout.razor` | — |
| Drawer logo in BeginnerLayout uses inline `font-size:.85rem` / `.70rem` | `BeginnerLayout.razor` | inline style |
| Brand text uses `Typo.h6` in BeginnerLayout but `Typo.subtitle1` in AdminLayout | Both layouts | inconsistent |

### `MainLayout.razor` is a dead bare-HTML layout

`MainLayout.razor` is a pre-MudBlazor remnant — it renders a bare `<div class="page">` with a hard-coded "About" link. Any page that accidentally inherits it gets an unstyled, broken shell. It should be replaced with a redirect or removed, with pages that reference it updated to use `AdminLayout` or `BeginnerLayout`.

---

## Affected Files

| File | Change Type |
|------|-------------|
| `Components/Layout/BeginnerNavMenu.razor` | Redesign — 3 sections, no advanced items, "Ready for more?" footer |
| `Components/Layout/AdminLayout.razor` | Remove `Dense="true"`, bump AppBar font sizes |
| `Components/Layout/BeginnerLayout.razor` | Standardize brand text Typo, remove inline font-size styles |
| `Components/Layout/MainLayout.razor` | Replace body with `<RedirectTo Url="@NavConstants.Dashboard" />` (or delete if no pages reference it) |

---

## Task List

### 7.1 — Redesign `BeginnerNavMenu.razor` (3 sections, ≤7 links)

**Target structure:**

```
GET STARTED (always visible)
  Home
  Getting Started

MY TOPICS
  View My Topics        ← replaces "Create a Topic" + "View My Topics"
  Send a Message

MY CONSUMERS
  View My Consumers     ← replaces "Create a Consumer" + "View My Consumers"

[footer banner]
  "Ready to explore more? →  Switch to Advanced"
```

Remove entirely from the Beginner nav:
- RELIABILITY section (DLQ, Sagas, Outbox)
- PLATFORM section (Connectors, Functions, BeepQL, Schemas)
- Separate "Create a Topic" link (topic creation is accessible from the My Topics page)
- Separate "Create a Consumer" link (consumer creation is accessible from the My Consumers page)

**Footer CTA:** A `MudNavLink` or `MudButton` styled differently at the bottom of the drawer pointing to `/beginner/settings` or triggering the mode switch. Label: "Ready to explore more?" with a right-arrow. This is the in-nav equivalent of the AppBar toggle.

---

### 7.2 — Add "Ready for more?" footer in drawer

**File:** `Components/Layout/BeginnerNavMenu.razor`

After the MY CONSUMERS section:

```razor
<MudDivider Class="my-2" />
<div class="beep-nav-upgrade-cta">
    <MudText Typo="Typo.caption" Color="Color.Secondary" Class="px-3 pt-1">
        Ready to explore more?
    </MudText>
    <MudNavLink Href="@NavConstants.BeginnerSettings"
                Icon="@Icons.Material.Filled.RocketLaunch"
                Style="font-weight:600">
        Switch to Advanced View
    </MudNavLink>
</div>
```

Add to `app.css`:
```css
.beep-nav-upgrade-cta .mud-nav-link {
    color: var(--beep-brand-primary) !important;
}
```

> Note: Clicking this nav link goes to `/beginner/settings` which can show the mode toggle prominently, OR if Phase 5 is complete the `BeginnerSettings` page can call `ModeService.SetModeAsync(UIMode.Advanced)` directly.

---

### 7.3 — `AdminLayout.razor`: remove `Dense="true"`

**File:** `Components/Layout/AdminLayout.razor`

```razor
@* Before *@
<MudAppBar Elevation="2" Color="Color.Surface" Dense="true">

@* After *@
<MudAppBar Elevation="2" Color="Color.Surface">
```

The MudBlazor default AppBar height is 64px; dense is 48px. Removing `Dense` gives operators a more comfortable click target and removes the cramped feel.

---

### 7.4 — `AdminLayout.razor`: bump AppBar font sizes

**File:** `Components/Layout/AdminLayout.razor`

| Element | Before | After |
|---------|--------|-------|
| Cluster name `font-size` | `.78rem` | `.875rem` |
| Environment chip `font-size` | `.66rem` | `.75rem` |
| Environment chip `height` | `20px` | `22px` |
| Health chip `font-size` | `.66rem` | `.75rem` |
| Health chip `height` | `18px` | `20px` |
| Version text | `Typo.caption` | `Typo.body2` |

---

### 7.5 — `BeginnerLayout.razor`: standardize brand and drawer fonts

**File:** `Components/Layout/BeginnerLayout.razor`

1. Change brand `MudText` from `Typo.h6` → `Typo.subtitle1` to match `AdminLayout` (consistent AppBar weight).
2. In drawer header, replace inline `font-size:.85rem;font-weight:700` on `<span>` with a CSS class `beep-drawer-logo-title`.
3. Replace inline `font-size:.70rem;opacity:.55` on sub-span with CSS class `beep-drawer-logo-sub`.

Add to `app.css`:
```css
.beep-drawer-logo-title { font-size: .9rem; font-weight: 700; }
.beep-drawer-logo-sub   { font-size: .75rem; opacity: .55; }
```

---

### 7.6 — `MainLayout.razor`: retire the dead bare-HTML layout

**File:** `Components/Layout/MainLayout.razor`

Check if any `@layout MainLayout` directive exists in the codebase. If no pages reference it, replace the body with a silent redirect:

```razor
@inherits LayoutComponentBase
@inject NavigationManager Nav

@code {
    protected override void OnInitialized()
        => Nav.NavigateTo(NavConstants.Dashboard, replace: true);
}
```

If pages do reference it, update those pages to use `@layout AdminLayout` and then apply the redirect body.

---

### 7.7 — Build verification

`dotnet build` → 0 errors. Manual checklist:

- [ ] Beginner nav has exactly 3 sections + footer CTA
- [ ] DLQ, Sagas, Outbox, Connectors, Functions, BeepQL, Schemas are **not** in the Beginner nav
- [ ] Admin AppBar is visibly taller and text is readable without squinting
- [ ] `MainLayout.razor` no longer renders the bare HTML skeleton
- [ ] Build: 0 errors

---

## Acceptance Criteria

- [ ] Beginner nav: ≤7 links, 3 sections, 0 advanced-concept entries
- [ ] "Ready to explore more?" CTA visible at the bottom of the Beginner drawer
- [ ] `AdminLayout` AppBar height is the MudBlazor default (64px) — not `Dense`
- [ ] No page renders with the old bare `MainLayout` HTML shell
- [ ] Build: 0 errors
