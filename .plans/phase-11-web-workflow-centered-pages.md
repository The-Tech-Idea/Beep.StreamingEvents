# Phase 11: Web Workflow-Centered Pages

**Feature Area:** Web Admin UI, Beginner Workflows, Page Domain Services, Navigation
**Status:** In Progress
**Last Updated:** 2026-05-05

---

## Overview

The Blazor web surface under `Beep.StreamingEvents.Web.Web/Components/Pages/` should be revised around user workflows instead of subsystem-first screens. The target state is a workflow-centered admin UI where each page helps the user complete one outcome, advanced detail is progressively disclosed, and page-owned behavior moves into `.razor.cs` files plus page/domain services.

### Scope
- `Beep.StreamingEvents.Web.Web/Components/Pages/**/*`
- Adjacent workflow surfaces in `Components/Wizards/**/*`
- Page/domain services in `Services/**/*`
- Shared workflow cards, empty states, and next-step copy used by pages

### UX / Architecture Principles
- One page owns one user outcome; avoid mixing multiple workflows on one screen.
- Razor files stay markup-first; page behavior moves into `.razor.cs` partials.
- Repeated workflow rules, summaries, and action labels move into page/domain services.
- Beginner flows start with tasks and next actions; advanced detail is present but secondary.
- Navigation and page copy should describe outcomes, not only technical nouns.

---

## Current Survey

The current `Components/Pages` survey shows several clusters that still break the target model:

- `Components/Pages/**/*` no longer carries inline `@code` blocks or direct `@inject` usage in Razor; the page surface now follows the markup-first `.razor` + `.razor.cs` pattern end to end.
- `Tools/ImportExportPage.razor`, `Tools/DiagnosticsPage.razor`, setup/auth pages, and the remaining small infrastructure pages were refactored into code-behind partials.
- Remaining workflow cleanup is now concentrated in pages or services that still compute summaries, filtering, or next-step labels inline rather than through dedicated page/domain services.
- Some technical services still own filtering, summaries, and workflow copy that should move toward stronger domain-service boundaries.

---

## Feature Work

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Inventory workflow gaps across `Components/Pages/**/*` | Done | High | - | Inline `@code`, direct service injection, and technical-first layouts surveyed across Beginner, Tools, Auth, Setup, and shared admin pages |
| 2 | Create a dedicated web workflow-centered phase plan | Done | High | - | This document tracks the UI/page refactor separately from runtime phases |
| 3 | Refactor `Tools/ImportExportPage` into a workflow-centered page with page/domain service support | Done | High | Task 2 | First implementation slice: make import/export outcome-driven, move behavior into `.razor.cs`, and add a tools workflow service |
| 4 | Convert high-traffic beginner pages to markup + code-behind (`BeginnerHome`, `MyTopicsList`, `MyConsumersList`, `BeginnerSchemaList`) | Done | High | Task 3 | `BeginnerHome`, `MyTopicsList`, `MyConsumersList`, and `BeginnerSchemaList` now use dedicated beginner page/domain services |
| 5 | Rework beginner reliability pages around incident workflows (`DlqBeginnerBrowser`, `OutboxBeginnerMonitor`, `SagaBeginnerTracker`, `BeginnerReliability`) | Done | High | Task 4 | Beginner reliability overview, dashboard, DLQ, outbox, and saga routes now use dedicated page/domain services or shared beginner reliability services |
| 6 | Refactor auth and first-run pages (`LoginPage`, `LogoutPage`, `Setup/WizardStep*`) into workflow-centered entry/exit flows | Done | High | Task 4 | `LoginPage`, `LogoutPage`, and all four setup wizard steps now use dedicated page/domain services |
| 7 | Rework admin tools pages (`DiagnosticsPage`, `ImportExportPage`, encryption and utility pages) around operator workflows | In Progress | High | Task 3 | Import/export, diagnostics, encryption, and the security overview now use workflow-centered code-behind plus dedicated page/domain services |
| 8 | Add page/domain services for pages that still compute workflow summaries and next-step labels inline | In Progress | High | Tasks 4-7 | Import/export, diagnostics, beginner home, beginner reliability, encryption, and the security overview now use dedicated services; continue applying the same pattern |
| 9 | Reshape navigation and landing pages so grouped routes reflect outcomes instead of technical categories alone | In Progress | Medium | Tasks 4-8 | Beginner and advanced side menus now regroup routes around workflows; `/cluster` now acts as a record directory with a selected-cluster parent page, and streams can inherit cluster context from that parent |

---

## Fix Work

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Remove inline `@code` and direct `@inject` usage from targeted Pages surfaces | Done | High | Tasks 3-7 | `Components/Pages/**/*` now uses `.razor.cs` partials for page behavior |
| 2 | Remove invalid MudBlazor interaction attributes on workflow cards and clickable surfaces | In Progress | Medium | Tasks 3-7 | Prefer `@onclick` and existing utility classes like `cursor-pointer` |
| 3 | Clear warnings on touched page/dialog/service slices as each workflow pass lands | In Progress | Medium | Tasks 3-8 | Beginner service nullability, tenant-detail nullability, auth/setup validation, beginner platform metric warnings, and several safe non-UI warning clusters are cleared; the repo analyzer now scopes CA2007 off for the Blazor Web.Web project and backend cleanup continues in ApiService |
| 4 | Normalize page-level copy so headings, empty states, and actions explain outcomes | TODO | Medium | Tasks 4-9 | Replace technical labels with workflow language where needed |

---

## Enhancement Work

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Introduce reusable workflow cards for task selection on beginner and tools pages | In Progress | Medium | Task 3 | Import/export and diagnostics now use workflow-card layout; continue on beginner landing pages |
| 2 | Standardize page summaries and “what happens next” banners | TODO | Medium | Tasks 4-8 | Show selected workflow, preview text, and next-step context |
| 3 | Add progressive disclosure for advanced options within beginner-safe workflows | TODO | Medium | Tasks 4-7 | Advanced settings should be secondary, not the first thing the user sees |
| 4 | Add workflow-specific empty states with clear recovery or follow-up actions | TODO | Medium | Tasks 4-8 | Avoid dead-end empty grids |

---

## Implemented Slices

- `Tools/ImportExportPage`: moved to `.razor` + `.razor.cs`, added `IImportExportWorkflowDomainService`, and restructured import/export around concrete operator outcomes.
- `Tools/DiagnosticsPage`: moved to `.razor` + `.razor.cs`, added `IDiagnosticsWorkflowDomainService`, and restructured diagnostics around full review, deployment readiness, and security review workflows.
- `Beginner/Home/BeginnerHome`: moved to `.razor` + `.razor.cs`, added `IBeginnerHomePageService` and `IBeginnerHomeDomainService`, and pulled beginner recommendation/state logic out of Razor.
- `Beginner/GettingStarted/GettingStarted`: moved to `.razor` + `.razor.cs` and now keeps beginner onboarding mode-switching behavior out of Razor while preserving the guided-tour flow.
- `Beginner/MyStreams/MyTopicsList`: moved to `.razor` + `.razor.cs`, added `IBeginnerTopicsPageService` and `IBeginnerTopicsDomainService`, and pulled loading/search/summary guidance out of Razor.
- `Beginner/MyConsumers/MyConsumersList`: moved to `.razor` + `.razor.cs`, added `IBeginnerConsumersPageService` and `IBeginnerConsumersDomainService`, and pulled attention/recommendation/state rules out of Razor.
- `Beginner/Schema/BeginnerSchemaList`: moved to `.razor` + `.razor.cs`, added `IBeginnerSchemasPageService` and `IBeginnerSchemasDomainService`, and pulled schema summary/recommendation logic out of Razor.
- `Beginner/Settings/BeginnerSettings`: moved to `.razor` + `.razor.cs` and now keeps mode switching plus demo-mode actions out of Razor while preserving the beginner settings workflow.
- `Wizards/Consumers/CreateConsumerWizard`: moved to `.razor` + `.razor.cs` and now keeps wizard behavior out of Razor while preserving the beginner create-consumer flow.
- `Auth/LoginPage` and `Auth/LogoutPage`: moved to `.razor` + `.razor.cs`, added `IAdminAccessPageService` and `IAdminAccessWorkflowDomainService`, and pulled auth entry/exit workflow logic out of Razor.
- `Setup/WizardStep1`: moved to `.razor` + `.razor.cs`, added `ISetupStorageStepPageService` and `ISetupStorageStepDomainService`, and pulled provider guidance and submission flow out of Razor.
- `Setup/WizardStep2`: moved to `.razor` + `.razor.cs`, added `ISetupAdminAccountStepPageService` and `ISetupAdminAccountStepDomainService`, and pulled admin-account workflow state out of Razor.
- `Setup/WizardStep3`: moved to `.razor` + `.razor.cs`, added `ISetupAuthModeStepPageService` and `ISetupAuthModeStepDomainService`, and pulled auth-mode validation/guidance out of Razor.
- `Setup/WizardStep4`: moved to `.razor` + `.razor.cs`, added `ISetupReviewStepPageService` and `ISetupReviewStepDomainService`, and pulled summary/finalization logic out of Razor.
- `Layout/NavMenu` and `Layout/BeginnerNavMenu`: moved navigation structure into code-behind models, regrouped advanced routes around operator workflows, widened beginner navigation to the workflow pages already built, and removed the inline-styled beginner upgrade link.
- `Beginner/Reliability/ReliabilityDashboard` and `BeginnerReliability`: moved to `.razor` + `.razor.cs`, reuse `IBeginnerReliabilityDashboardPageService` and `IBeginnerReliabilityDashboardDomainService`, and fixed the beginner reliability summary counts by loading them through a shared reliability snapshot service.
- `Beginner/Reliability/DlqBeginnerBrowser`: moved to `.razor` + `.razor.cs`, added `IBeginnerDlqPageService` and `IBeginnerDlqDomainService`, and reworked the page around retry-first guidance plus shared relative-time/summary logic.
- `Beginner/Reliability/OutboxBeginnerMonitor`: moved to `.razor` + `.razor.cs`, added `IBeginnerOutboxPageService` and `IBeginnerOutboxDomainService`, and reworked the page around delivery-backlog guidance plus shared status/count formatting.
- `Beginner/Reliability/SagaBeginnerTracker`: moved to `.razor` + `.razor.cs`, added `IBeginnerSagaPageService` and `IBeginnerSagaDomainService`, and reworked the page around workflow-status guidance plus shared status/count formatting.
- `Beginner/Reliability/BeginnerReliability`: kept the existing `.razor` + `.razor.cs` split and now exposes an explicit advanced exit to the Reliability hub so the secondary overview route keeps its domain context.
- `Beginner/Platform/PlatformDashboard` and `Beginner/Platform/BeginnerBeepQL`: moved to `.razor` + `.razor.cs` and now keep beginner platform loading, query building, and advanced handoff behavior out of Razor while preserving the beginner platform workflow.
- `Counter`, `Error`, `Navigation/LegacyRouteRedirect`, `Reliability/DlqEntryDetail`, and `Schema/CheckCompatibilityDialog`: moved to `.razor` + `.razor.cs` so the remaining small page-level infrastructure and detail surfaces no longer keep inline page logic or direct injections in Razor.
- `Wizards/Topics/CreateTopicWizard`, `Wizards/Messages/SendMessageWizard`, and `Wizards/Consumers/CreateConsumerWizard`: beginner create/send/consume wizards now expose explicit advanced exits to the matching advanced Topics, Messages, and Consumer Groups surfaces instead of trapping the user in beginner-only flow.
- `Wizards/Platform/CreateConnectorWizard` and `Wizards/Platform/DeployFunctionWizard`: beginner platform wizards now expose explicit advanced exits to the matching advanced Connectors and Functions surfaces so workflow escalation stays inside the platform family.
- `Wizards/Reliability/RetryDlqWizard`: moved to `.razor` + `.razor.cs` and now exposes an explicit advanced exit to the matching advanced DLQ surface instead of trapping retry workflow users in beginner-only flow.
- `Encryption/EncryptionPage`: kept the existing `.razor` + `.razor.cs` split, added `IEncryptionPageService` and `IEncryptionWorkflowDomainService`, and moved encryption key/topic-config API orchestration plus workflow labels/filtering out of the component.
- `Security/SecurityOverviewPage`: kept the existing `.razor` + `.razor.cs` split, added `ISecurityOverviewPageService` and `ISecurityOverviewDomainService`, and moved admin security snapshot loading plus auth/audit status shaping out of the component.
- `Cluster/ClusterOverview`, `Cluster/ClusterDetailPage`, `ClusterTopology`, `NodeList`, `NodeDetail`, `ClusterConfig`, `LocalRuntime`, `Admin/ServicesPage`, `Streams/StreamsOverview`, and `Streams/StreamDetailPage`: the advanced cluster flow is now parent-first. `/cluster` is the cluster directory, `/cluster/records/{clusterId}` is the selected-cluster parent page, cluster child pages route back to that selected parent through breadcrumbs and hero actions, and the streams directory/detail can preserve cluster context when opened from that parent.

### Validation Notes

- Focused editor validation (`get_errors`) passed for the beginner streams and platform wizard Razor/code-behind slices touched in this workflow pass.
- Focused AppHost builds succeeded with an empty `build-errors-only.log` after both the streams-wizard and platform-wizard handoff edits.
- Browser verification confirmed the beginner workflow advanced exits land on `/streams/topics`, `/streams/messages`, `/streams/consumers`, `/platform/connectors`, `/platform/functions`, `/reliability`, and `/reliability/dlq` while switching UI mode to `advanced`.
- Focused editor validation also passed for `Beginner/GettingStarted/GettingStarted` and `Beginner/Settings/BeginnerSettings` after their code-behind extraction, and the focused AppHost build remained error-free afterward.
- Focused editor validation also passed for `Beginner/Platform/PlatformDashboard` and `Beginner/Platform/BeginnerBeepQL` after their code-behind extraction, and the next focused AppHost build remained error-free with the warning count reduced again.
- Focused editor validation also passed for the final remaining page pairs (`Counter`, `Error`, `LegacyRouteRedirect`, `DlqEntryDetail`, and `CheckCompatibilityDialog`), and the final focused AppHost build succeeded with an empty `build-errors-only.log`.
- Focused editor validation also passed for the beginner page services, `TenantDetail`, `LoginPage`, `WizardStep2`, `SetupAdminAccountStepPageService`, `ConnectorList`, and `PlatformDashboard` warning-cleanup slice; the latest focused AppHost build still succeeded with an empty `build-errors-only.log`, and the warning count dropped from 155 to 124.
- Focused editor validation also passed for the next warning-cleanup slices in `NodeList`, `RegisterNodeDialog`, `TopicList`, the repo-level `.editorconfig`, several ApiService endpoint groups (`GeoReplication`, `Query`, `Metrics`, `KvObjectStore`, `Mcp`, `Connector`, `Function`, `Message`), and the first `SqliteAdminDbContext` backend data-access block; follow-up focused AppHost builds continued to succeed with an empty `build-errors-only.log` while the warning cleanup moved from the Blazor UI layer into backend/library code.
- Focused `dotnet build` validation succeeded for `Beep.StreamingEvents.Web.Web/Beep.StreamingEvents.Web.Web.csproj` after the cluster-directory and selected-cluster hierarchy pass; only the repo's pre-existing MudBlazor analyzer warnings remained in unrelated files.

---

## First Implementation Slice

`Tools/ImportExportPage` is the first concrete slice for this phase because it currently combines inline logic, technical radio/select flows, and generic copy on a page that should instead start from the user’s outcome:

- Export a cluster package
- Export a topic snapshot
- Restore a package
- Replay imported topic data

The first implementation changes this page to:

- use a dedicated `IImportExportWorkflowDomainService`
- move behavior into `ImportExportPage.razor.cs`
- present export/import as guided workflows with selected-workflow summaries and next-step language

---

## Acceptance Criteria

- [ ] Targeted pages in this phase do not keep large inline `@code` blocks in Razor
- [ ] Touched pages use page/domain services for workflow-specific summaries, labels, and state shaping
- [ ] Beginner and admin pages present user outcomes and next actions before advanced detail
- [ ] Navigation and page copy align with workflow-centered grouping
- [ ] Every implementation slice is validated with the AppHost build before expanding scope