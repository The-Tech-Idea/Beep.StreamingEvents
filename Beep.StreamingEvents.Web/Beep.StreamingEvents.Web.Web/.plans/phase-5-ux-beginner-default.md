# Phase 5 — UX: Beginner-by-Default + Mode Switch

> **Goal:** New users always land in Beginner mode. Both layouts have a prominent, consistent mode-switch toggle. Switching mode navigates to the correct home page.

---

## Problem Statement

| # | Symptom | Root Cause |
|---|---------|------------|
| A | First-time users land in the full admin shell with 24+ nav links | `UIModeService.LoadModeAsync` falls back to `UIMode.Advanced` when no `localStorage` value exists |
| B | Beginner mode has no way to switch to Advanced from the AppBar — just a static text label | `BeginnerLayout.razor` renders `@(ModeService.CurrentMode == UIMode.Beginner ? "Beginner" : "Advanced")` with no click action |
| C | Admin mode has no way to return to Beginner mode | `AdminLayout.razor` AppBar has no mode-switch control at all |
| D | Mode switch and navigation are disconnected — calling `SetModeAsync` changes the label but leaves the user on the wrong-layout route | `UIModeService` fires `ModeChanged` but no subscriber navigates |

---

## Affected Files

| File | Change Type |
|------|-------------|
| `Services/UX/UIModeService.cs` | Default fallback changed from `Advanced` → `Beginner` |
| `Components/Shared/ModeSwitchToggle.razor` | **New** — shared AppBar chip |
| `Components/Shared/ModeSwitchToggle.razor.cs` | **New** — code-behind |
| `Components/Layout/AdminLayout.razor` | Wire `<ModeSwitchToggle>` into AppBar |
| `Components/Layout/BeginnerLayout.razor` | Replace bare text label with `<ModeSwitchToggle>` |

---

## Task List

### 5.1 — Change default mode to Beginner
**File:** `Services/UX/UIModeService.cs`

In `LoadModeAsync`, change the fallback:
```csharp
// Before
_currentMode = Enum.TryParse<UIMode>(modeString, true, out var mode) ? mode : UIMode.Advanced;

// After
_currentMode = Enum.TryParse<UIMode>(modeString, true, out var mode) ? mode : UIMode.Beginner;
```

---

### 5.2 — Create `ModeSwitchToggle.razor` component

**File:** `Components/Shared/ModeSwitchToggle.razor`

Renders as a `MudChip` or small `MudButton` in the AppBar:
- **Beginner mode** → chip reads "Simple View · Switch to Advanced ›" (Color.Primary, Variant.Outlined)
- **Advanced mode** → chip reads "Advanced View · Switch to Simple ›" (Color.Default, Variant.Text)

On click: calls `ModeService.SetModeAsync(newMode)` then `NavigationManager.NavigateTo(targetRoute)`.

Route logic:
- Beginner → Advanced: navigate to `NavConstants.Dashboard`
- Advanced → Beginner: navigate to `NavConstants.BeginnerHome`

Component is `@implements IDisposable` — subscribes to `ModeService.ModeChanged` to re-render when mode changes from outside.

---

### 5.3 — Wire `ModeSwitchToggle` into `AdminLayout.razor`

**File:** `Components/Layout/AdminLayout.razor`

In the AppBar, replace the `MudText` version label area (or add before the dark-mode button):
```razor
<ModeSwitchToggle Class="mr-1" />
```

---

### 5.4 — Wire `ModeSwitchToggle` into `BeginnerLayout.razor`

**File:** `Components/Layout/BeginnerLayout.razor`

Replace the existing mode-label `MudText`:
```razor
@* Before *@
<MudText Typo="Typo.body2" Color="Color.Secondary" Class="mx-2">
    @(ModeService.CurrentMode == UIMode.Beginner ? "Beginner" : "Advanced")
</MudText>

@* After *@
<ModeSwitchToggle Class="mx-1" />
```

Remove the `@inject IUIModeService ModeService` from `BeginnerLayout.razor` if it is only used by the removed label (the toggle owns it now).

---

### 5.5 — Build verification

`dotnet build` from solution root → 0 errors, 0 new warnings.

---

## Acceptance Criteria

- [ ] Fresh browser (no `localStorage`) opens at `/beginner`
- [ ] Clicking "Switch to Advanced" in Beginner AppBar navigates to `/dashboard` and AppBar now shows "Advanced View"
- [ ] Clicking "Switch to Simple" in Admin AppBar navigates to `/beginner` and AppBar now shows "Simple View"
- [ ] Mode preference survives page refresh
- [ ] Build: 0 errors
