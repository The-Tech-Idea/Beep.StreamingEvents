# Phase D — Reliability Wizards (DLQ, Sagas, Outbox, Schema)

> **Goal**: Create wizard-driven interfaces for reliability features: retrying failed messages, tracking sagas, monitoring outbox, and managing schemas.  
> **Output**: Four beginner-friendly wizards/pages for reliability management.  
> **Depends on**: Phase A (UX Architecture), Phase C (Core Wizards)  
> **Duration**: 4-5 days

---

## TODO Checklist

### D-1 — Retry DLQ Wizard

#### `Components/Wizards/Reliability/RetryDlqWizard.razor` + `.razor.cs`
- [ ] 3-step wizard for retrying dead letter queue entries:

**Step 1: Select Failed Messages**
- [ ] List of DLQ entries (simplified):
  - Checkboxes for multi-select
  - Each entry shows:
    - Original topic name
    - Error message (truncated)
    - Failed at (relative time: "2 hours ago")
    - Retry count ("Failed 3 times")
- [ ] "Select all" checkbox
- [ ] Filter by topic (dropdown)
- [ ] Search by error message

**Step 2: Retry Options**
- [ ] Retry strategy:
  - "Retry immediately"
  - "Retry with delay" (default: 5 minutes)
  - "Retry up to N times" (default: 3)
  - HelpTooltip: "Retrying gives the system another chance to process the message"
- [ ] "Modify message before retry" toggle:
  - If on: shows JSON editor with message content
  - Default: off (retry as-is)
  - AdvancedOptionsToggle reveals: header modification, partition override
- [ ] AdvancedOptionsToggle reveals:
  - Retry topic configuration
  - Backoff strategy (linear, exponential)
  - Circuit breaker settings

**Step 3: Confirm & Retry**
- [ ] Summary:
  - Number of messages to retry
  - Retry strategy
  - Estimated completion time
- [ ] "Retry Messages" button
- [ ] Progress indicator during retry
- [ ] Results:
  - Success count
  - Failure count (with new error messages)
  - "View retried messages" link

### D-2 — DLQ Browser (Beginner View)

#### `Components/Pages/Beginner/Reliability/DlqBeginnerBrowser.razor` + `.razor.cs`
- [ ] Simplified DLQ browser:
  - Card-based layout (not table)
  - Each card shows:
    - Error icon + error message
    - Original topic
    - Time failed
    - "Retry" button (opens RetryDlqWizard)
    - "View Details" button
    - "Discard" button (with confirmation)
- [ ] Empty state:
  - "No failed messages — everything is running smoothly!"
  - Green checkmark icon
- [ ] "What is the Dead Letter Queue?" ConceptCard
- [ ] Filter by topic, error type

### D-3 — Create Saga Wizard

#### `Components/Wizards/Reliability/CreateSagaWizard.razor` + `.razor.cs`
- [ ] 4-step wizard:

**Step 1: Purpose & Naming**
- [ ] "What process are you managing?" selector:
  - Order processing (Order → Payment → Inventory → Shipping)
  - User registration (Register → Verify → Activate → Notify)
  - Custom workflow
- [ ] Saga name input
- [ ] Description (optional)

**Step 2: Define Steps**
- [ ] Visual step builder:
  - "Add Step" button
  - Each step:
    - Step name
    - Topic to publish to
    - Timeout (default: 30 minutes)
    - "What happens if this step fails?" selector:
      - Skip this step
      - Retry (up to N times)
      - Compensate (run compensation action)
  - Drag-and-drop reordering
  - HelpTooltip: "Each step represents an action in your workflow"

**Step 3: Compensation Rules**
- [ ] For each step, define compensation:
  - "If Step X fails, undo by..."
  - Compensation topic selector
  - Compensation payload (JSON template)
  - AdvancedOptionsToggle reveals: compensation timeout, retry on compensation failure
- [ ] HelpTooltip: "Compensation undoes previous steps when something goes wrong"

**Step 4: Review & Create**
- [ ] Visual timeline of all steps
- [ ] Compensation summary
- [ ] "Create Saga" button
- [ ] Success message with "View Saga" link

#### `Components/Wizards/Reliability/Steps/SagaPurposeStep.razor`
- [ ] Step 1 implementation

#### `Components/Wizards/Reliability/Steps/SagaStepsStep.razor`
- [ ] Step 2 implementation

#### `Components/Wizards/Reliability/Steps/SagaCompensationStep.razor`
- [ ] Step 3 implementation

#### `Components/Wizards/Reliability/Steps/SagaReviewStep.razor`
- [ ] Step 4 implementation

### D-4 — Saga Tracker (Beginner View)

#### `Components/Pages/Beginner/Reliability/SagaBeginnerTracker.razor` + `.razor.cs`
- [ ] Simplified saga tracker:
  - List of active sagas as cards
  - Each card shows:
    - Saga name
    - Current step (highlighted)
    - Progress indicator (Step 3 of 5)
    - Status (Running, Completed, Failed, Compensating)
    - "View Details" button
  - Visual timeline on detail view:
    - Green steps = completed
    - Blue step = current
    - Red step = failed
    - Gray steps = pending
- [ ] Empty state: "No active workflows"
- [ ] "What is a Saga?" ConceptCard

### D-5 — Outbox Monitor (Beginner View)

#### `Components/Pages/Beginner/Reliability/OutboxBeginnerMonitor.razor` + `.razor.cs`
- [ ] Simplified outbox monitor:
  - Summary cards:
    - "Messages waiting to be sent" (count)
    - "Messages sent today" (count)
    - "Failed messages" (count with link to DLQ)
  - Recent outbox entries list:
    - Each entry shows:
      - Topic name
      - Status (Pending, Sent, Failed)
      - Time
  - "What is the Outbox?" ConceptCard
  - "What is the Outbox Pattern?"
    - Explanation: "When you save data and need to send a message, the outbox ensures both happen reliably"

### D-6 — Schema Management (Beginner View)

#### `Components/Pages/Beginner/Schema/BeginnerSchemaList.razor` + `.razor.cs`
- [ ] Simplified schema list:
  - Card-based layout
  - Each card shows:
    - Schema name
    - Topic it applies to
    - Version number
    - Compatibility mode (icon + label)
    - "View Schema" button
    - "Test Message" button (check if a message matches the schema)
- [ ] "Create Schema" wizard (simplified):

**Step 1: Select Topic**
- [ ] Topic selector
- [ ] "What is a schema?" help link

**Step 2: Define Schema**
- [ ] Visual schema builder (not JSON):
  - "Add Field" button
  - Each field:
    - Field name
    - Type (string, number, boolean, date, object, array)
    - Required toggle
  - AdvancedOptionsToggle reveals: JSON schema editor, default values, enum constraints

**Step 3: Review & Register**
- [ ] Schema preview (JSON)
- [ ] "Register Schema" button

### D-7 — Reliability Dashboard

#### `Components/Pages/Beginner/Reliability/ReliabilityDashboard.razor` + `.razor.cs`
- [ ] Page with `@page "/beginner/reliability"`
- [ ] Overview cards:
  - Failed Messages (DLQ count + trend)
  - Active Workflows (Saga count)
  - Outbox Status (pending count)
  - Schema Health (validation failures)
- [ ] Quick actions:
  - "Retry failed messages" → opens DLQ browser
  - "View active workflows" → opens saga tracker
  - "Check outbox" → opens outbox monitor
- [ ] Alerts section:
  - Recent reliability alerts
  - "What does this mean?" explanations

### D-8 — Reliability Help Content

- [ ] Add to `help-content.json`:
  - "Dead Letter Queue" — what it is, why messages fail, how to retry
  - "Saga" — what it is, distributed transactions, compensation
  - "Outbox Pattern" — what it is, why it matters, how it works
  - "Schema" — what it is, validation, compatibility modes
  - "Compensation" — undoing steps in a saga
  - "Compatibility" — forward, backward, full compatibility

---

## Target File List

| File | Project | Action |
|------|---------|--------|
| `Components/Wizards/Reliability/RetryDlqWizard.razor` | Web.Web | Create |
| `Components/Wizards/Reliability/RetryDlqWizard.razor.cs` | Web.Web | Create |
| `Components/Wizards/Reliability/CreateSagaWizard.razor` | Web.Web | Create |
| `Components/Wizards/Reliability/CreateSagaWizard.razor.cs` | Web.Web | Create |
| `Components/Wizards/Reliability/Steps/SagaPurposeStep.razor` | Web.Web | Create |
| `Components/Wizards/Reliability/Steps/SagaStepsStep.razor` | Web.Web | Create |
| `Components/Wizards/Reliability/Steps/SagaCompensationStep.razor` | Web.Web | Create |
| `Components/Wizards/Reliability/Steps/SagaReviewStep.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Reliability/DlqBeginnerBrowser.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Reliability/DlqBeginnerBrowser.razor.cs` | Web.Web | Create |
| `Components/Pages/Beginner/Reliability/SagaBeginnerTracker.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Reliability/SagaBeginnerTracker.razor.cs` | Web.Web | Create |
| `Components/Pages/Beginner/Reliability/OutboxBeginnerMonitor.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Reliability/OutboxBeginnerMonitor.razor.cs` | Web.Web | Create |
| `Components/Pages/Beginner/Schema/BeginnerSchemaList.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Schema/BeginnerSchemaList.razor.cs` | Web.Web | Create |
| `Components/Pages/Beginner/Reliability/ReliabilityDashboard.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Reliability/ReliabilityDashboard.razor.cs` | Web.Web | Create |
| `Data/HelpContent/help-content.json` | Web.Web | Edit — add reliability entries |

---

## Verification Criteria

1. DLQ browser shows failed messages as cards
2. Retry wizard allows selecting and retrying messages
3. Retry progress shows during operation
4. Create Saga wizard builds step-by-step workflows
5. Visual timeline renders saga progress
6. Outbox monitor shows pending/sent/failed counts
7. Schema list displays as cards with version info
8. Schema creation wizard uses visual builder
9. Reliability dashboard aggregates all reliability metrics
10. All help tooltips display correct content
11. Empty states show on all pages when no data

---

*Last updated: 2026-05-02*
