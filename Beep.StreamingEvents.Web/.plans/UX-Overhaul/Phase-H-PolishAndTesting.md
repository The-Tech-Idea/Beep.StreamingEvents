# Phase H — Polish, Accessibility, Demo Mode & Testing

> **Goal**: Final polish across all beginner and advanced interfaces: responsive design, accessibility compliance, demo mode data generation, and end-to-end testing.  
> **Output**: A production-ready dual-mode UI that works on all devices and is accessible to all users.  
> **Depends on**: All previous phases (A through G)  
> **Duration**: 4-5 days

---

## TODO Checklist

### H-1 — Responsive Design

#### Mobile (320px - 767px)
- [ ] All pages usable on mobile:
  - Stacked layouts (no side-by-side)
  - Full-width buttons and inputs
  - Collapsible sections
  - Swipe-friendly lists
  - Touch-friendly tap targets (min 44x44px)
- [ ] Navigation:
  - Hamburger menu on mobile
  - Bottom navigation bar for key actions
  - Swipe to go back
- [ ] Wizards:
  - One step per screen
  - Full-width action buttons
  - Progress indicator at top
- [ ] Tables:
  - Convert to card layout on mobile
  - Horizontal scroll for wide tables
  - Hidden columns accessible via "Show details"

#### Tablet (768px - 1023px)
- [ ] Two-column layouts where appropriate
- [ ] Side-by-side forms on wide screens
- [ ] Split view for list + detail pages
- [ ] Floating action buttons for primary actions

#### Desktop (1024px+)
- [ ] Full multi-column layouts
- [ ] Sidebars visible by default
- [ ] Hover effects enabled
- [ ] Keyboard shortcuts active

### H-2 — Accessibility (WCAG 2.1 AA)

#### Color & Contrast
- [ ] All text meets 4.5:1 contrast ratio
- [ ] Status colors distinguishable by more than color alone
- [ ] Color-blind friendly palette (use icons + colors)
- [ ] Dark mode maintains contrast ratios

#### Keyboard Navigation
- [ ] All interactive elements reachable via Tab
- [ ] Visible focus indicators (not default browser outline)
- [ ] Logical tab order (top to bottom, left to right)
- [ ] Skip to main content link
- [ ] Escape closes modals, dialogs, dropdowns

#### Screen Reader Support
- [ ] ARIA labels on all interactive elements
- [ ] ARIA live regions for dynamic content updates
- [ ] ARIA roles on structural elements
- [ ] Alt text on all icons with meaning
- [ ] Hidden decorative icons (aria-hidden="true")
- [ ] Form field labels associated with inputs
- [ ] Error messages linked to fields via aria-describedby

#### Wizard Accessibility
- [ ] Each wizard step has descriptive heading
- [ ] Step changes announced to screen readers
- [ ] Validation errors announced immediately
- [ ] "Advanced Options" toggle state announced
- [ ] Review summary readable in sequence

#### Form Accessibility
- [ ] Required fields marked with `aria-required`
- [ ] Validation errors in `aria-invalid` fields
- [ ] Error messages in `aria-describedby` elements
- [ ] Group related fields with fieldset/legend
- [ ] Helper text associated with inputs

### H-3 — Demo Mode Data Generation

#### `Beep.StreamingEvents.Web.ApiService/Services/DemoDataService.cs`
- [ ] Implement demo data generation:
  ```csharp
  public interface IDemoDataService
  {
      Task LoadScenarioAsync(string scenario, CancellationToken ct = default);
      Task ResetScenarioAsync(CancellationToken ct = default);
      Task ClearAllDemoDataAsync(CancellationToken ct = default);
  }
  ```
- [ ] Demo scenarios:
  - **E-Commerce**:
    - Topics: `orders`, `payments`, `inventory`, `shipping`, `notifications`
    - Consumer groups: `order-processor`, `payment-handler`, `inventory-manager`
    - Sample messages: 100 per topic
    - 2 DLQ entries (failed payments)
    - 1 active saga (order processing workflow)
  - **IoT Sensors**:
    - Topics: `temperature-readings`, `humidity-readings`, `alerts`
    - Consumer groups: `alert-monitor`, `data-aggregator`
    - Sample messages: 500 per topic
    - 1 connector (file source for sensor calibration data)
  - **User Activity**:
    - Topics: `page-views`, `clicks`, `signups`, `errors`
    - Consumer groups: `analytics-pipeline`, `error-monitor`
    - Sample messages: 200 per topic
    - 2 schemas (page-view schema, error schema)

#### Demo Data Isolation
- [ ] All demo data in `demo-` namespace prefix
- [ ] Demo data separate from production data
- [ ] Demo mode banner always visible
- [ ] Operations in demo mode logged with "DEMO" tag

### H-4 — Loading States

#### Skeleton Loaders
- [ ] Replace all loading spinners with skeleton loaders:
  - Table skeletons (rows of gray bars)
  - Card skeletons (gray card shapes)
  - Metric card skeletons (large gray boxes)
  - Chart skeletons (gray chart area)
  - Form skeletons (gray input shapes)
- [ ] Use existing `TableLoadingSkeleton.razor` and `StatCardLoadingSkeleton.razor`
- [ ] Create new skeletons where needed:
  - `WizardStepSkeleton.razor`
  - `NavMenuSkeleton.razor`

#### Loading Patterns
- [ ] Initial page load: full skeleton
- [ ] Data refresh: partial skeleton (only updating sections)
- [ ] Form submission: button spinner (not full page)
- [ ] Navigation: immediate visual feedback

### H-5 — Error Handling

#### Error Boundaries
- [ ] Blazor error boundary on all pages:
  - "Something went wrong" message
  - "Try again" button
  - "Report issue" link
- [ ] Component-level error boundaries for non-critical sections:
  - Charts (fallback to text if chart fails)
  - Real-time updates (fallback to polling if SignalR fails)

#### User-Friendly Error Messages
- [ ] Translate technical errors to user-friendly messages:
  - "Topic name already exists" (not "Unique constraint violation")
  - "Could not connect to Kafka cluster. Check the server address and credentials." (not "Connection refused")
  - "Message format is invalid JSON" (not "JsonReaderException")
- [ ] Error suggestions:
  - "Try a different name"
  - "Check your network connection"
  - "Validate your JSON at jsonlint.com"
- [ ] Error context:
  - What happened
  - Why it might have happened
  - What to do next

### H-6 — Performance Optimizations

#### Rendering
- [ ] Virtualize long lists (MudBlazor Virtualize component)
- [ ] Lazy-load charts (only render when visible)
- [ ] Debounce search inputs (300ms)
- [ ] Throttle real-time updates (max 1 update per 2 seconds)
- [ ] Cache static data (help content, templates)

#### Network
- [ ] HTTP client connection pooling
- [ ] Response caching for frequently-read data
- [ ] Cancel in-flight requests on navigation
- [ ] Abort controller for long-running operations

#### Bundle Size
- [ ] Verify no unused JavaScript
- [ ] Minify CSS in production
- [ ] Lazy-load heavy components (JSON editor, charts)

### H-7 — Testing

#### Unit Tests
- [ ] Test all services:
  - `UIModeService` (mode switching, persistence)
  - `HelpContentService` (content retrieval, caching)
  - `TemplateService` (template application, overrides)
  - `WizardNavigationService` (step tracking, validation)
  - `DemoModeService` (demo isolation, reset)
- [ ] Test Fluxor reducers:
  - All state transitions
  - Edge cases (empty state, invalid actions)

#### Component Tests
- [ ] Test key components with bUnit:
  - `ModeToggle` (renders, toggles mode)
  - `WizardBase` (renders steps, navigation)
  - `HelpTooltip` (renders, shows content)
  - `TaskCard` (renders, fires click event)
  - `CommandPalette` (renders, filters results)
  - `JsonEditor` (renders, validates JSON)

#### Integration Tests
- [ ] Test API endpoints:
  - `POST /api/v1/ui/mode` (set mode, persist)
  - `GET /api/v1/templates` (list templates, filter)
  - `POST /api/v1/demo/load` (load scenario, verify data)
  - `GET /api/v1/tools/diagnostics` (run checks, return results)

#### E2E Tests (Playwright)
- [ ] Test user flows:
  - Beginner creates topic via wizard
  - Beginner sends message via wizard
  - Beginner retries DLQ messages
  - User switches between Beginner and Advanced modes
  - Advanced user uses command palette to navigate
  - Advanced user exports cluster configuration
  - Demo mode loads and isolates data

### H-8 — Documentation

#### In-App Documentation
- [ ] Update help content for all new features
- [ ] Add tutorial videos (optional, link placeholders)
- [ ] Add "What's New" modal for first launch after upgrade

#### Developer Documentation
- [ ] Update `MASTER-PLAN.md` with implementation notes
- [ ] Document wizard architecture
- [ ] Document mode switching system
- [ ] Document demo data generation

---

## Target File List

| File | Project | Action |
|------|---------|--------|
| `Services/DemoDataService.cs` | ApiService | Create |
| `Components/Shared/Loading/WizardStepSkeleton.razor` | Web.Web | Create |
| `Components/Shared/Loading/NavMenuSkeleton.razor` | Web.Web | Create |
| `Components/Shared/Error/PageErrorBoundary.razor` | Web.Web | Create |
| `wwwroot/css/responsive.css` | Web.Web | Create |
| `wwwroot/css/accessibility.css` | Web.Web | Create |
| `Tests/UIModeServiceTests.cs` | Web.Tests | Create |
| `Tests/HelpContentServiceTests.cs` | Web.Tests | Create |
| `Tests/TemplateServiceTests.cs` | Web.Tests | Create |
| `Tests/WizardNavigationServiceTests.cs` | Web.Tests | Create |
| `Tests/Components/ModeToggleTests.cs` | Web.Tests | Create |
| `Tests/Components/WizardBaseTests.cs` | Web.Tests | Create |
| `Tests/Endpoints/ToolsEndpointsTests.cs` | Web.Tests | Create |
| `E2E/BeginnerFlowTests.cs` | Web.Tests | Create |
| `E2E/AdvancedFlowTests.cs` | Web.Tests | Create |
| `E2E/ModeSwitchingTests.cs` | Web.Tests | Create |
| `Components/Pages/**/*.razor` | Web.Web | Edit — add responsive classes |
| `Components/Pages/**/*.razor` | Web.Web | Edit — add ARIA attributes |

---

## Verification Criteria

1. All pages responsive on mobile (320px), tablet (768px), desktop (1024px)
2. Lighthouse accessibility score >= 90
3. Screen reader can navigate all pages
4. Keyboard navigation works without mouse
5. Demo mode loads e-commerce scenario with sample data
6. Demo mode operations isolated from production
7. Skeleton loaders show on all loading states
8. Error boundaries catch and display errors gracefully
9. All unit tests pass
10. All component tests pass
11. All integration tests pass
12. E2E tests pass for critical user flows
13. No JavaScript console errors
14. No Blazor rendering errors
15. `dotnet build` → 0 errors, 0 warnings

---

## Phase Completion Checklist

- [ ] All phases (A through H) implemented
- [ ] All tests passing
- [ ] Accessibility audit complete
- [ ] Responsive design verified on all breakpoints
- [ ] Demo mode functional with all scenarios
- [ ] Documentation updated
- [ ] Code review complete
- [ ] Performance benchmarks acceptable
- [ ] Ready for production deployment

---

*Last updated: 2026-05-02*
