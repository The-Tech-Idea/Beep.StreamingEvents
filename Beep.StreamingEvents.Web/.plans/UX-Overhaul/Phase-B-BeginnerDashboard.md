# Phase B — Beginner Dashboard & Onboarding

> **Goal**: Create the Beginner Mode home dashboard with guided onboarding, task-oriented cards, and a "Getting Started" flow.  
> **Output**: A beginner-friendly landing page that guides users through their first actions.  
> **Depends on**: Phase A (UX Architecture)  
> **Duration**: 3-4 days

---

## TODO Checklist

### B-1 — Beginner Home Page

#### `Components/Pages/Beginner/Home/BeginnerHome.razor` + `.razor.cs`
- [ ] Page with `@page "/beginner"`
- [ ] Welcome section:
  - "Welcome to Beep Streaming" heading
  - Short explanation: "Beep Streaming helps you send and receive messages between applications reliably."
  - ConceptCard: "What is event streaming?"
- [ ] Quick stats section (simplified):
  - Number of topics (big number + label)
  - Number of consumer groups
  - Messages today (if available)
  - System status (green "All Good" or red "Issues Detected")
- [ ] Task cards section:
  - "What would you like to do?" heading
  - TaskCard: "Create your first topic"
  - TaskCard: "Send a test message"
  - TaskCard: "Set up a consumer"
  - TaskCard: "Check for failed messages"
- [ ] Recent activity section:
  - Last 5 events (simplified: "Message sent to orders-topic", "Consumer group created")
- [ ] Getting Started link:
  - "New here? Take the guided tour" → links to `/beginner/getting-started`

### B-2 — Getting Started Page

#### `Components/Pages/Beginner/GettingStarted/GettingStarted.razor` + `.razor.cs`
- [ ] Page with `@page "/beginner/getting-started"`
- [ ] Multi-step guided tour (not a modal wizard, a full page):
  - **Step 1: What is Event Streaming?**
    - Visual diagram: App A → Beep Streaming → App B
    - "Think of it like a post office for your applications"
    - Key terms: Topic, Message, Consumer
  - **Step 2: How Beep Streaming Works**
    - Publishers send messages to topics
    - Consumers read messages from topics
    - Beep Streaming ensures reliable delivery
    - Diagram with animation
  - **Step 3: Your First Topic**
    - Explanation of topics
    - "Ready to create one?" → launches Create Topic wizard
  - **Step 4: Your First Consumer**
    - Explanation of consumers and consumer groups
    - "Ready to set one up?" → launches Create Consumer wizard
  - **Step 5: Monitoring**
    - How to check if messages are flowing
    - Where to find metrics and alerts
  - **Step 6: What's Next**
    - Links to advanced features
    - "Switch to Advanced Mode when you're ready"
- [ ] Progress indicator at top
- [ ] "Skip tour" button
- [ ] "Take me back to this anytime" link saved to dashboard

### B-3 — Task Card Components

#### `Components/Shared/Actions/TaskCard.razor` + `.razor.cs`
- [ ] Properties:
  - `Icon` (MudBlazor icon)
  - `Title` (string)
  - `Description` (string)
  - `ActionText` (string — button label)
  - `OnClick` (EventCallback)
  - `Difficulty` (enum: Beginner, Intermediate, Advanced)
- [ ] Layout:
  - Icon on left
  - Title and description in center
  - Action button on right
  - Hover effect (lift shadow)
  - Responsive: stacks vertically on mobile

#### `Components/Shared/Actions/QuickActionCard.razor` + `.razor.cs`
- [ ] Properties:
  - `Icon`
  - `Title`
  - `NavigationUrl`
- [ ] Simpler than TaskCard — just icon + title, navigates on click
- [ ] Grid layout: 4 per row on desktop, 2 per row on tablet, 1 on mobile

### B-4 — Simplified Metrics Display

#### `Components/Shared/Beginner/SimpleMetricCard.razor`
- [ ] Beginner-friendly metric display:
  - Large number
  - Human-readable label ("Topics you have", not "Topic Count")
  - Trend indicator (up/down arrow if trend available)
  - Color-coded status (green = good, yellow = warning, red = problem)
- [ ] No charts, no complex graphs
- [ ] Tooltip with "What does this mean?" explanation

### B-5 — Beginner My Topics List

#### `Components/Pages/Beginner/MyStreams/MyTopicsList.razor` + `.razor.cs`
- [ ] Page with `@page "/beginner/my-topics"`
- [ ] Simplified topic list:
  - Card-based layout (not table)
  - Each card shows:
    - Topic name (large)
    - Description (if set)
    - Message count (approximate: "~1.2K messages")
    - Status badge (Active, Inactive)
    - "View Details" button
    - "Send Message" quick action
- [ ] "Create New Topic" button (prominent, top-right)
- [ ] Empty state:
  - "You don't have any topics yet"
  - "Create your first topic to get started"
  - Large "Create Topic" button
- [ ] Search bar (simple text filter)
- [ ] No pagination — show all (beginners have few topics)

### B-6 — Beginner My Consumers List

#### `Components/Pages/Beginner/MyConsumers/MyConsumersList.razor` + `.razor.cs`
- [ ] Page with `@page "/beginner/my-consumers"`
- [ ] Simplified consumer list:
  - Card-based layout
  - Each card shows:
    - Consumer group name
    - Topic it reads from
    - Status (Running, Stopped, Error)
    - Lag indicator ("Up to date" or "Behind by ~500 messages")
    - "View Details" button
- [ ] "Create New Consumer" button
- [ ] Empty state similar to topics

### B-7 — Beginner Reliability Page

#### `Components/Pages/Beginner/Reliability/BeginnerReliability.razor` + `.razor.cs`
- [ ] Page with `@page "/beginner/reliability"`
- [ ] Simplified reliability view:
  - "Failed Messages" card:
    - Count of DLQ entries
    - "Review failed messages" button → opens simplified DLQ browser
  - "Processing Workflows" card:
    - Active saga count
    - "View workflows" button
- [ ] No technical terms without tooltips
- [ ] "What is reliability?" ConceptCard

### B-8 — Beginner Settings Page

#### `Components/Pages/Beginner/Settings/BeginnerSettings.razor` + `.razor.cs`
- [ ] Page with `@page "/beginner/settings"`
- [ ] Settings sections:
  - **Appearance**:
    - Dark mode toggle
  - **Mode**:
    - "Switch to Advanced Mode" button (prominent)
    - Explanation: "Advanced mode gives you full control over all settings"
  - **Demo Mode**:
    - Toggle demo mode on/off
    - "Load demo data" button
    - "Reset demo data" button
  - **Help & Support**:
    - "Retake guided tour" button
    - Link to documentation
    - Link to community/support
  - **About**:
    - Version number
    - License info

### B-9 — Onboarding State Management

#### `OnboardingState` (new Fluxor slice or extend existing)
- [ ] Track:
  - `HasCompletedTour` (bool)
  - `TourLastCompletedAt` (DateTime?)
  - `DismissedCards` (list of dismissed task card IDs)
  - `CurrentStep` (for multi-step getting started)
- [ ] Actions:
  - `CompleteTourAction`
  - `DismissCardAction`
  - `ResetOnboardingAction`
- [ ] Effects:
  - Persist to localStorage

### B-10 — API Integration

- [ ] Wire beginner pages to existing `IStreamingAdminClient` methods:
  - `GetClusterSummaryAsync` for dashboard stats
  - `ListTopicsAsync` for topic list
  - `ListConsumerGroupsAsync` for consumer list
  - `GetDlqSummaryAsync` for reliability card
- [ ] Add loading states (skeleton loaders)
- [ ] Add error states with retry buttons
- [ ] Add empty states with helpful messages

---

## Target File List

| File | Project | Action |
|------|---------|--------|
| `Components/Pages/Beginner/Home/BeginnerHome.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Home/BeginnerHome.razor.cs` | Web.Web | Create |
| `Components/Pages/Beginner/GettingStarted/GettingStarted.razor` | Web.Web | Create |
| `Components/Pages/Beginner/GettingStarted/GettingStarted.razor.cs` | Web.Web | Create |
| `Components/Pages/Beginner/MyStreams/MyTopicsList.razor` | Web.Web | Create |
| `Components/Pages/Beginner/MyStreams/MyTopicsList.razor.cs` | Web.Web | Create |
| `Components/Pages/Beginner/MyConsumers/MyConsumersList.razor` | Web.Web | Create |
| `Components/Pages/Beginner/MyConsumers/MyConsumersList.razor.cs` | Web.Web | Create |
| `Components/Pages/Beginner/Reliability/BeginnerReliability.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Reliability/BeginnerReliability.razor.cs` | Web.Web | Create |
| `Components/Pages/Beginner/Settings/BeginnerSettings.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Settings/BeginnerSettings.razor.cs` | Web.Web | Create |
| `Components/Shared/Beginner/SimpleMetricCard.razor` | Web.Web | Create |
| `Store/Onboarding/OnboardingState.cs` | Web.Web | Create |
| `Store/Onboarding/OnboardingActions.cs` | Web.Web | Create |
| `Store/Onboarding/OnboardingReducers.cs` | Web.Web | Create |
| `Store/Onboarding/OnboardingEffects.cs` | Web.Web | Create |

---

## Verification Criteria

1. Navigate to `/beginner` → Beginner home page renders
2. Welcome section with explanation displays
3. Quick stats show real data from cluster
4. Task cards are clickable and navigate to wizards (or show "coming soon")
5. Getting Started tour renders with all 6 steps
6. Progress through tour works (Next/Back)
7. "Skip tour" returns to home
8. My Topics list shows topics as cards
9. Empty state displays when no topics exist
10. Settings page has mode switch, demo toggle, help links
11. All pages have loading skeletons
12. All pages have error states with retry

---

*Last updated: 2026-05-02*
