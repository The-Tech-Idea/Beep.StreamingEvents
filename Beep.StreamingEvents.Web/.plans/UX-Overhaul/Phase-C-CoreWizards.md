# Phase C — Core Wizards (Topics, Consumers, Messages)

> **Goal**: Create wizard-driven interfaces for the three most common beginner tasks: creating topics, setting up consumers, and sending messages.  
> **Output**: Three complete wizards with sensible defaults, inline help, advanced options toggles, and review steps.  
> **Depends on**: Phase A (UX Architecture), Phase B (Beginner Dashboard)  
> **Duration**: 5-7 days

---

## TODO Checklist

### C-1 — Wizard Base Components

#### `Components/Shared/Wizard/WizardBase.razor`
- [ ] Reusable wizard shell:
  - Title bar with close button
  - Step indicator (numbered circles + labels)
  - Step content area (renders child content)
  - Navigation footer (Back, Next, Cancel)
  - "Advanced Options" toggle in footer
  - Responsive: stacks on mobile
- [ ] CSS styling:
  - MudBlazor theme integration
  - Smooth transitions between steps
  - Disabled state for invalid steps

#### `Components/Shared/Wizard/WizardStep.razor`
- [ ] Individual step container:
  - Step title and description
  - Content slot (for step-specific form)
  - Validation status indicator
  - HelpTooltip link
- [ ] Automatic validation tracking via `WizardNavigationService`

#### `Components/Shared/Wizard/StepIndicator.razor`
- [ ] Visual step progress:
  - Numbered circles
  - Connecting lines
  - Completed steps get checkmark
  - Current step gets highlight
  - Future steps get muted style

#### `Components/Shared/Wizard/WizardReviewSummary.razor`
- [ ] Summary table showing all settings:
  - Section headers
  - Setting name and value
  - "Edit" button per section (jumps back to that step)
  - Advanced settings in collapsible section
- [ ] "Confirm and Create" button at bottom

### C-2 — Create Topic Wizard

#### `Components/Wizards/Topics/CreateTopicWizard.razor` + `.razor.cs`
- [ ] 4-step wizard:

**Step 1: Purpose & Naming**
- [ ] "What will you use this topic for?" selector:
  - Simple events (notifications, logs)
  - Order processing (business transactions)
  - Data streaming (IoT, analytics)
  - Custom (I know what I need)
- [ ] Topic name input:
  - Validation: alphanumeric, hyphens, underscores only
  - Auto-suggest based on purpose
  - HelpTooltip: "Topic names should be descriptive and unique"
- [ ] Description input (optional)
- [ ] Template picker: "Start from a template" → opens `TemplatePicker`

**Step 2: Basic Configuration**
- [ ] Number of partitions:
  - Slider: 1-12 (beginner range)
  - Default: 3
  - HelpTooltip: "More partitions = more parallel processing"
  - AdvancedOptionsToggle reveals: full range (1-100), partition key strategy
- [ ] Retention period:
  - Dropdown: 1 hour, 1 day, 7 days, 30 days, 90 days, forever
  - Default: 7 days
  - AdvancedOptionsToggle reveals: custom retention in hours, size-based retention
- [ ] Replication factor:
  - Dropdown: 1 (single node), 2, 3
  - Default: 1
  - HelpTooltip: "Replication keeps copies of your data on multiple nodes"
  - AdvancedOptionsToggle reveals: min in-sync replicas, acks setting

**Step 3: Security & Access**
- [ ] "Who can send messages?" selector:
  - Everyone (no restrictions)
  - Only me
  - Specific users/roles
  - HelpTooltip: "Access control prevents unauthorized access"
  - AdvancedOptionsToggle reveals: ACL rules, tenant isolation, API key scopes
- [ ] "Who can read messages?" selector (same options)
- [ ] Schema validation toggle:
  - "Validate message format" (on/off)
  - Default: off
  - HelpTooltip: "Schema validation ensures messages follow a consistent format"
  - AdvancedOptionsToggle reveals: schema registry, compatibility mode (forward, backward, full)

**Step 4: Review & Create**
- [ ] `WizardReviewSummary` with all settings
- [ ] Validation check: name unique, settings valid
- [ ] "Create Topic" button with loading spinner
- [ ] Success message with options:
  - "View topic" → navigate to topic detail
  - "Send a test message" → opens Send Message wizard
  - "Create another topic" → restart wizard

#### `Components/Wizards/Topics/Steps/TopicPurposeStep.razor`
- [ ] Step 1 implementation

#### `Components/Wizards/Topics/Steps/TopicConfigStep.razor`
- [ ] Step 2 implementation

#### `Components/Wizards/Topics/Steps/TopicSecurityStep.razor`
- [ ] Step 3 implementation

#### `Components/Wizards/Topics/Steps/TopicReviewStep.razor`
- [ ] Step 4 implementation

### C-3 — Create Consumer Wizard

#### `Components/Wizards/Consumers/CreateConsumerWizard.razor` + `.razor.cs`
- [ ] 4-step wizard:

**Step 1: Purpose & Naming**
- [ ] "What will this consumer do?" selector:
  - Process all messages from a topic
  - Process specific types of messages
  - Archive messages to storage
  - Custom
- [ ] Consumer group name input:
  - Validation rules
  - HelpTooltip: "Consumer groups let multiple applications share the work"
- [ ] Topic selector (dropdown of existing topics)
- [ ] Description (optional)

**Step 2: Basic Configuration**
- [ ] Offset reset policy:
  - "Start from the beginning" (earliest)
  - "Start from now" (latest)
  - Default: "Start from now"
  - HelpTooltip: "This determines where to start reading messages"
- [ ] Processing mode:
  - "Process as fast as possible"
  - "Process one at a time" (safer, slower)
  - Default: "Process one at a time"
  - AdvancedOptionsToggle reveals: max concurrent messages, batch size, poll interval
- [ ] Error handling:
  - "Log errors and continue"
  - "Send failed messages to Dead Letter Queue"
  - "Stop on error"
  - Default: "Send to DLQ"
  - HelpTooltip: "DLQ stores failed messages so you can retry them later"
  - AdvancedOptionsToggle reveals: retry count, retry delay, circuit breaker

**Step 3: Message Handling**
- [ ] "What should happen to each message?" selector:
  - Mark as processed (default)
  - Forward to another topic
  - Store in database
  - Call external service
  - AdvancedOptionsToggle reveals: custom handler configuration, transformation rules
- [ ] Message filter (optional):
  - "Only process messages where..." (key contains, header matches, value contains)
  - Default: process all messages
  - AdvancedOptionsToggle reveals: complex filter expressions (BeepQL)

**Step 4: Review & Create**
- [ ] `WizardReviewSummary`
- [ ] "Create Consumer" button
- [ ] Success message with options:
  - "View consumer" → navigate to consumer detail
  - "Create another consumer"

#### `Components/Wizards/Consumers/Steps/ConsumerPurposeStep.razor`
- [ ] Step 1 implementation

#### `Components/Wizards/Consumers/Steps/ConsumerConfigStep.razor`
- [ ] Step 2 implementation

#### `Components/Wizards/Consumers/Steps/ConsumerHandlerStep.razor`
- [ ] Step 3 implementation

#### `Components/Wizards/Consumers/Steps/ConsumerReviewStep.razor`
- [ ] Step 4 implementation

### C-4 — Send Message Wizard

#### `Components/Wizards/Messages/SendMessageWizard.razor` + `.razor.cs`
- [ ] 3-step wizard:

**Step 1: Select Topic**
- [ ] Topic selector (dropdown with search)
- [ ] Shows topic info: partition count, current message count
- [ ] "Create a new topic" link → opens Create Topic wizard

**Step 2: Compose Message**
- [ ] Message key input (optional):
  - HelpTooltip: "Keys ensure related messages go to the same partition"
- [ ] Message value:
  - JSON editor with syntax highlighting
  - Template selector: "Start with a template"
  - Format button (pretty-print JSON)
  - Validate button (check JSON validity)
  - AdvancedOptionsToggle reveals: headers (key-value pairs), timestamp, partition override
- [ ] "Preview" button → shows how the message will look

**Step 3: Send & Confirm**
- [ ] Message summary:
  - Topic name
  - Key (if set)
  - Value preview (first 200 chars)
  - Partition (if specified)
- [ ] "Send Message" button
- [ ] Success message:
  - "Message sent successfully!"
  - Offset/position info
  - "Send another message" button
  - "View topic" button

#### `Components/Wizards/Messages/Steps/MessageTopicStep.razor`
- [ ] Step 1 implementation

#### `Components/Wizards/Messages/Steps/MessageComposeStep.razor`
- [ ] Step 2 implementation

#### `Components/Wizards/Messages/Steps/MessageSendStep.razor`
- [ ] Step 3 implementation

### C-5 — Wizard Validation System

- [ ] Each step validates independently:
  - Required fields filled
  - Format validation (JSON, naming rules)
  - Business rule validation (topic name uniqueness)
- [ ] Real-time validation feedback:
  - Green checkmark next to valid fields
  - Red error message below invalid fields
- [ ] Step completion tracking:
  - "Next" button disabled until step is valid
  - Step indicator shows validation status
- [ ] Cross-step validation:
  - Review step validates all accumulated data
  - API-level validation on create

### C-6 — Wizard API Integration

- [ ] Wire wizards to existing `IStreamingAdminClient` methods:
  - `CreateTopicAsync` → Topic wizard
  - `CreateConsumerGroupAsync` → Consumer wizard
  - `PublishMessageAsync` → Message wizard
- [ ] Handle API errors gracefully:
  - Display user-friendly error messages
  - Suggest fixes (e.g., "Topic name already exists — try a different name")
  - Retry option on network errors
- [ ] Loading states:
  - Spinner on "Create"/"Send" buttons
  - Progress indicator for long operations

### C-7 — Template Integration

- [ ] Wire `TemplatePicker` into wizards:
  - "Start from template" button on Step 1 of each wizard
  - Template selection pre-fills form fields
  - User can modify template defaults
- [ ] Template-to-wizard field mapping:
  - Topic templates → Topic wizard fields
  - Consumer templates → Consumer wizard fields

---

## Target File List

| File | Project | Action |
|------|---------|--------|
| `Components/Shared/Wizard/WizardBase.razor` | Web.Web | Create |
| `Components/Shared/Wizard/WizardStep.razor` | Web.Web | Create |
| `Components/Shared/Wizard/StepIndicator.razor` | Web.Web | Create |
| `Components/Shared/Wizard/WizardReviewSummary.razor` | Web.Web | Create |
| `Components/Wizards/Topics/CreateTopicWizard.razor` | Web.Web | Create |
| `Components/Wizards/Topics/CreateTopicWizard.razor.cs` | Web.Web | Create |
| `Components/Wizards/Topics/Steps/TopicPurposeStep.razor` | Web.Web | Create |
| `Components/Wizards/Topics/Steps/TopicConfigStep.razor` | Web.Web | Create |
| `Components/Wizards/Topics/Steps/TopicSecurityStep.razor` | Web.Web | Create |
| `Components/Wizards/Topics/Steps/TopicReviewStep.razor` | Web.Web | Create |
| `Components/Wizards/Consumers/CreateConsumerWizard.razor` | Web.Web | Create |
| `Components/Wizards/Consumers/CreateConsumerWizard.razor.cs` | Web.Web | Create |
| `Components/Wizards/Consumers/Steps/ConsumerPurposeStep.razor` | Web.Web | Create |
| `Components/Wizards/Consumers/Steps/ConsumerConfigStep.razor` | Web.Web | Create |
| `Components/Wizards/Consumers/Steps/ConsumerHandlerStep.razor` | Web.Web | Create |
| `Components/Wizards/Consumers/Steps/ConsumerReviewStep.razor` | Web.Web | Create |
| `Components/Wizards/Messages/SendMessageWizard.razor` | Web.Web | Create |
| `Components/Wizards/Messages/SendMessageWizard.razor.cs` | Web.Web | Create |
| `Components/Wizards/Messages/Steps/MessageTopicStep.razor` | Web.Web | Create |
| `Components/Wizards/Messages/Steps/MessageComposeStep.razor` | Web.Web | Create |
| `Components/Wizards/Messages/Steps/MessageSendStep.razor` | Web.Web | Create |

---

## Verification Criteria

1. Create Topic wizard opens from Beginner home and Topics list
2. All 4 steps render with correct content
3. Purpose selector updates defaults based on selection
4. Template picker pre-fills form fields
5. Advanced Options toggle reveals hidden settings
6. Validation prevents invalid topic creation
7. Topic creation succeeds and shows success message
8. Create Consumer wizard follows same pattern
9. Send Message wizard composes and sends valid JSON
10. All wizards handle API errors gracefully
11. "Advanced Options" button visible on every step
12. Wizard state persists if user navigates away and returns

---

*Last updated: 2026-05-02*
