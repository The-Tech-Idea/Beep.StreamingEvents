# Phase G — Advanced Mode Enhancements

> **Goal**: Enhance the existing Advanced mode with power-user features: command palette, JSON editor, batch operations, and keyboard shortcuts.  
> **Output**: A more efficient Advanced mode for experienced users.  
> **Depends on**: Phase A (UX Architecture)  
> **Duration**: 3-4 days

---

## TODO Checklist

### G-1 — Command Palette

#### `Components/Shared/Advanced/CommandPalette.razor` + `.razor.cs`
- [ ] Keyboard-triggered command palette:
  - Trigger: `Ctrl+K` / `Cmd+K`
  - Overlay with search input
  - Results list below input
- [ ] Search categories:
  - **Pages**: Navigate to any page
  - **Actions**: Create topic, send message, run diagnostics, etc.
  - **Topics**: Navigate to topic detail
  - **Consumers**: Navigate to consumer detail
  - **Settings**: Jump to specific settings
- [ ] Result display:
  - Icon + title + category badge
  - Keyboard navigation (arrow keys)
  - Enter to execute/click
  - Esc to close
- [ ] Recent commands (last 5):
  - Shown when input is empty
  - "Recently used" label
- [ ] Command execution:
  - Page navigation → navigate
  - Action → open relevant wizard/dialog
  - Topic/Consumer → navigate to detail page

#### `Components/Shared/Advanced/CommandPalette.razor.js`
- [ ] JavaScript for keyboard event handling:
  ```javascript
  window.commandPalette = {
      init: (dotNetHelper) => {
          document.addEventListener('keydown', (e) => {
              if ((e.ctrlKey || e.metaKey) && e.key === 'k') {
                  e.preventDefault();
                  dotNetHelper.invokeMethodAsync('TogglePalette');
              }
              if (e.key === 'Escape') {
                  dotNetHelper.invokeMethodAsync('ClosePalette');
              }
          });
      }
  };
  ```

### G-2 — JSON Editor Component

#### `Components/Shared/Advanced/JsonEditor.razor` + `.razor.cs`
- [ ] Code editor with:
  - Syntax highlighting (using lightweight approach or embedded library)
  - Line numbers
  - Auto-indent
  - JSON validation (red underline on invalid JSON)
  - Format button (pretty-print)
  - Copy button
  - Fullscreen toggle
- [ ] Properties:
  - `Value` (string, two-way binding)
  - `ReadOnly` (bool)
  - `Height` (string, default "400px")
  - `OnValidate` (EventCallback<bool>) — fires on validation change
- [ ] Uses:
  - Topic configuration editing
  - Message composition (in Advanced mode)
  - Schema editing
  - Import/export preview
  - Wizard advanced options (JSON config preview)

### G-3 — Batch Operations

#### `Components/Shared/Advanced/BatchActionToolbar.razor` + `.razor.cs`
- [ ] Toolbar that appears when items are selected:
  - Selected count ("3 topics selected")
  - Batch actions:
    - Delete (with confirmation)
    - Export
    - Modify (bulk config change)
    - Move (to different tenant/namespace)
  - "Select All" button
  - "Clear Selection" button
- [ ] Integration with existing list pages:
  - Topic list
  - Consumer group list
  - Schema list
  - Connector list
  - DLQ entries
- [ ] Confirmation dialog:
  - "You are about to delete 3 topics"
  - List of affected items
  - "Confirm" button (disabled for 3 seconds to prevent accidents)
  - "Cancel" button
- [ ] Progress tracking:
  - Progress bar for batch operations
  - Success/failure count
  - Error details for failed items

#### Batch Operation API Integration
- [ ] Extend existing API endpoints to support batch operations:
  - `DELETE /api/v1/topics` (with body: array of topic names)
  - `DELETE /api/v1/consumers` (with body: array of group names)
  - `POST /api/v1/topics/export` (with body: array of topic names)
- [ ] Or implement batch as sequential single operations with progress tracking

### G-4 — Keyboard Shortcuts

#### `Components/Shared/Advanced/KeyboardShortcuts.razor` + `.razor.cs`
- [ ] Global keyboard shortcut handler:
  - Register shortcuts per page/component
  - Prevent conflicts with browser shortcuts
  - Show/hide shortcut help modal
- [ ] Shortcut reference table:

| Shortcut | Action | Scope |
|----------|--------|-------|
| `Ctrl+K` | Open command palette | Global |
| `Ctrl+N` | New topic | Topics page |
| `Ctrl+F` | Focus search/filter | All list pages |
| `Ctrl+R` | Refresh data | All pages |
| `Ctrl+E` | Export current view | All list pages |
| `Ctrl+D` | Delete selected items | All list pages (with selection) |
| `?` | Show keyboard shortcuts modal | Global |
| `G` then `D` | Go to Dashboard | Global |
| `G` then `T` | Go to Topics | Global |
| `G` then `C` | Go to Consumers | Global |
| `G` then `M` | Go to Messages | Global |
| `G` then `S` | Go to Schemas | Global |
| `G` then `X` | Go to DLQ | Global |
| `Esc` | Close modal/palette/dialog | Global |
| `J` then `K` | Navigate list items up/down | All list pages |

#### `Components/Shared/Advanced/ShortcutsModal.razor`
- [ ] Modal showing all available shortcuts
- [ ] Triggered by `?` key or toolbar button
- [ ] Grouped by category (Global, Navigation, Editing)
- [ ] Searchable

### G-5 — Advanced Topic Detail Enhancements

#### Enhancements to existing `TopicDetail.razor`
- [ ] Add tabs for different views:
  - **Overview** (existing)
  - **Partitions** (existing)
  - **Messages** (existing)
  - **Configuration** (JSON editor for raw config)
  - **Metrics** (detailed time-series charts)
  - **Consumers** (list of consumer groups reading from this topic)
- [ ] Add "View as JSON" button on configuration tab
- [ ] Add "Edit JSON" button (with validation and save)

### G-6 — Advanced Consumer Detail Enhancements

#### Enhancements to existing `ConsumerGroupDetail.razor`
- [ ] Add tabs:
  - **Overview** (existing)
  - **Lag** (existing lag charts)
  - **Members** (existing)
  - **Configuration** (JSON editor)
  - **Offsets** (raw offset table)
- [ ] Add "Reset Offsets" wizard (simplified version of existing dialog)

### G-7 — Diagnostic Panel

#### `Components/Shared/Advanced/DiagnosticPanel.razor` + `.razor.cs`
- [ ] Inline diagnostic panel (not full page):
  - Quick health checks
  - Current metrics
  - Recent errors
  - "Run full diagnostics" link → navigates to Tools/Diagnostics page
- [ ] Accessible from:
  - Header toolbar (Advanced mode only)
  - Keyboard shortcut (`Ctrl+Shift+D`)
- [ ] Slides in from right side
- [ ] Auto-refreshes every 30 seconds

### G-8 — Advanced Mode Help

- [ ] Add to `help-content.json`:
  - "Command Palette" — how to use, available commands
  - "JSON Configuration" — editing raw config, validation
  - "Batch Operations" — selecting and modifying multiple items
  - "Keyboard Shortcuts" — full shortcut reference
- [ ] Beginner mode hides all advanced features
- [ ] Advanced mode shows "Tip: Press Ctrl+K for quick access" on first use

---

## Target File List

| File | Project | Action |
|------|---------|--------|
| `Components/Shared/Advanced/CommandPalette.razor` | Web.Web | Create |
| `Components/Shared/Advanced/CommandPalette.razor.cs` | Web.Web | Create |
| `Components/Shared/Advanced/JsonEditor.razor` | Web.Web | Create |
| `Components/Shared/Advanced/JsonEditor.razor.cs` | Web.Web | Create |
| `Components/Shared/Advanced/BatchActionToolbar.razor` | Web.Web | Create |
| `Components/Shared/Advanced/BatchActionToolbar.razor.cs` | Web.Web | Create |
| `Components/Shared/Advanced/KeyboardShortcuts.razor` | Web.Web | Create |
| `Components/Shared/Advanced/KeyboardShortcuts.razor.cs` | Web.Web | Create |
| `Components/Shared/Advanced/ShortcutsModal.razor` | Web.Web | Create |
| `Components/Shared/Advanced/DiagnosticPanel.razor` | Web.Web | Create |
| `Components/Shared/Advanced/DiagnosticPanel.razor.cs` | Web.Web | Create |
| `wwwroot/js/commandpalette.js` | Web.Web | Create |
| `Components/Pages/Advanced/Topics/TopicDetail.razor` | Web.Web | Edit — add tabs |
| `Components/Pages/Advanced/Consumers/ConsumerGroupDetail.razor` | Web.Web | Edit — add tabs |

---

## Verification Criteria

1. `Ctrl+K` opens command palette
2. Command palette searches pages, actions, topics, consumers
3. Enter executes selected command
4. JSON editor validates and formats JSON
5. Batch toolbar appears when items selected
6. Batch delete shows confirmation dialog
7. Batch operations show progress
8. `?` opens keyboard shortcuts modal
9. All keyboard shortcuts work as documented
10. Diagnostic panel slides in from right
11. Advanced features hidden in Beginner mode
12. No console errors from keyboard event handlers

---

*Last updated: 2026-05-02*
