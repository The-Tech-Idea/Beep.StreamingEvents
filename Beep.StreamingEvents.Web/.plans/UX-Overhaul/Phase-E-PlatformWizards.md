# Phase E — Platform Wizards (Connectors, Functions, BeepQL, Geo-Replication)

> **Goal**: Create wizard-driven interfaces for platform features: connectors, stream functions, BeepQL queries, and geo-replication.  
> **Output**: Four beginner-friendly wizards/pages for platform management.  
> **Depends on**: Phase A (UX Architecture), Phase C (Core Wizards)  
> **Duration**: 5-7 days

---

## TODO Checklist

### E-1 — Create Connector Wizard

#### `Components/Wizards/Platform/CreateConnectorWizard.razor` + `.razor.cs`
- [ ] 4-step wizard:

**Step 1: Connector Type & Purpose**
- [ ] "What do you want to connect?" selector:
  - Read from a file (Source connector)
  - Read from a database (Source connector)
  - Write to a file (Sink connector)
  - Write to a database (Sink connector)
  - Read from HTTP API (Source connector)
  - Write to HTTP API (Sink connector)
  - HelpTooltip: "Source connectors bring data in, Sink connectors send data out"
- [ ] Connector name input
- [ ] Description (optional)

**Step 2: Source/Destination Configuration**
- [ ] Dynamic form based on connector type:
  - **File Source**:
    - File path
    - File format (JSON, CSV, text)
    - Polling interval (default: 30 seconds)
  - **Database Source**:
    - Connection string
    - Table/query
    - Polling interval
    - AdvancedOptionsToggle reveals: incrementing column, timestamp column
  - **File Sink**:
    - Output file path
    - File format
    - Batch size
  - **Database Sink**:
    - Connection string
    - Table name
    - Write mode (Insert, Upsert)
    - AdvancedOptionsToggle reveals: primary key, batch size, transaction settings
- [ ] "Test Connection" button

**Step 3: Topic Mapping**
- [ ] For Source connectors:
  - "Which topic should data go to?" selector
  - "Create a new topic" link
  - Data transformation (optional):
    - "Use data as-is"
    - "Wrap in envelope" (adds metadata)
    - Custom transformation
    - AdvancedOptionsToggle reveals: field mapping, JSON path extraction
- [ ] For Sink connectors:
  - "Which topic should data come from?" selector
  - Message field mapping (optional)
  - AdvancedOptionsToggle reveals: filter conditions, transformation rules

**Step 4: Review & Create**
- [ ] Connector summary
- [ ] Connection test result
- [ ] "Create & Start Connector" button
- [ ] Success message with "View Connector" link

#### `Components/Wizards/Platform/Steps/ConnectorTypeStep.razor`
- [ ] Step 1 implementation

#### `Components/Wizards/Platform/Steps/ConnectorConfigStep.razor`
- [ ] Step 2 implementation

#### `Components/Wizards/Platform/Steps/ConnectorMappingStep.razor`
- [ ] Step 3 implementation

#### `Components/Wizards/Platform/Steps/ConnectorReviewStep.razor`
- [ ] Step 4 implementation

### E-2 — Deploy Function Wizard

#### `Components/Wizards/Platform/DeployFunctionWizard.razor` + `.razor.cs`
- [ ] 4-step wizard:

**Step 1: Function Type & Purpose**
- [ ] "What should the function do?" selector:
  - Filter messages (only pass certain messages through)
  - Transform messages (change message format)
  - Aggregate messages (combine multiple messages)
  - Enrich messages (add extra data)
  - Custom function
  - HelpTooltip: "Functions process messages as they flow through topics"
- [ ] Function name input
- [ ] Description (optional)

**Step 2: Input & Output**
- [ ] Input topic selector
- [ ] Output topic selector (or "Create new topic")
- [ ] HelpTooltip: "Functions read from one topic and write to another"

**Step 3: Function Logic**
- [ ] For Filter functions:
  - Visual filter builder:
    - "Filter messages where..."
    - Field selector, operator (equals, contains, >, <), value
    - "Add condition" button (AND/OR logic)
  - AdvancedOptionsToggle reveals: BeepQL filter expression
- [ ] For Transform functions:
  - Visual transform builder:
    - Field mapping (source field → target field)
    - Value transformation (uppercase, lowercase, date format)
    - Add/remove fields
  - AdvancedOptionsToggle reveals: JavaScript/BeepQL transform script
- [ ] For Aggregate functions:
  - Aggregation type (count, sum, average, min, max)
  - Window size (1 minute, 5 minutes, 1 hour)
  - Group by field
  - AdvancedOptionsToggle reveals: custom aggregation expression

**Step 4: Review & Deploy**
- [ ] Function summary
- [ ] Logic preview
- [ ] "Deploy & Start Function" button
- [ ] Success message with "View Function" link

#### `Components/Wizards/Platform/Steps/FunctionTypeStep.razor`
- [ ] Step 1 implementation

#### `Components/Wizards/Platform/Steps/FunctionIOStep.razor`
- [ ] Step 2 implementation

#### `Components/Wizards/Platform/Steps/FunctionLogicStep.razor`
- [ ] Step 3 implementation

#### `Components/Wizards/Platform/Steps/FunctionReviewStep.razor`
- [ ] Step 4 implementation

### E-3 — BeepQL Console (Beginner View)

#### `Components/Pages/Beginner/Platform/BeginnerBeepQL.razor` + `.razor.cs`
- [ ] Beginner-friendly query interface:
  - **Query Builder** (visual, not code):
    - "I want to..." selector:
      - Find messages from a topic
      - Count messages
      - Filter messages
      - Group messages
    - Dynamic form builds based on selection:
      - Topic selector
      - Filter conditions
      - Time range
    - "Run Query" button
  - **Results View**:
    - Table of results
    - "Show as JSON" toggle
    - "Export results" button
  - **BeepQL Code View** (AdvancedOptionsToggle):
    - Full BeepQL editor with syntax highlighting
    - Auto-generated from visual builder
    - Editable for advanced users
  - **Saved Queries**:
    - "Save this query" button
    - List of saved queries
    - Click to re-run
  - "What is BeepQL?" ConceptCard
    - "BeepQL is a query language for searching through your streaming data"

### E-4 — Geo-Replication Setup Wizard

#### `Components/Wizards/Platform/SetupGeoReplicationWizard.razor` + `.razor.cs`
- [ ] 4-step wizard:

**Step 1: Purpose & Naming**
- [ ] "What are you connecting?" selector:
  - Another Beep Streaming cluster
  - Remote data center
  - Cloud region
  - Disaster recovery
- [ ] Replication policy name
- [ ] Description

**Step 2: Remote Cluster**
- [ ] Remote cluster connection:
  - Host/address
  - Port
  - Authentication (API key, certificate)
  - "Test Connection" button
- [ ] AdvancedOptionsToggle reveals: TLS settings, compression, bandwidth limits

**Step 3: Replication Rules**
- [ ] "What should be replicated?" selector:
  - All topics
  - Specific topics (multi-select)
  - Topics matching pattern
- [ ] Replication direction:
  - One-way (this cluster → remote)
  - Two-way (bidirectional)
  - HelpTooltip: "Two-way replication keeps both clusters in sync"
- [ ] Conflict resolution (for two-way):
  - Last write wins
  - This cluster wins
  - Remote cluster wins
  - AdvancedOptionsToggle reveals: timestamp-based, vector clocks

**Step 4: Review & Enable**
- [ ] Replication summary
- [ ] "Enable Replication" button
- [ ] Success message with monitoring link

#### `Components/Wizards/Platform/Steps/GeoRepPurposeStep.razor`
- [ ] Step 1 implementation

#### `Components/Wizards/Platform/Steps/GeoRepClusterStep.razor`
- [ ] Step 2 implementation

#### `Components/Wizards/Platform/Steps/GeoRepRulesStep.razor`
- [ ] Step 3 implementation

#### `Components/Wizards/Platform/Steps/GeoRepReviewStep.razor`
- [ ] Step 4 implementation

### E-5 — Beginner Platform Dashboard

#### `Components/Pages/Beginner/Platform/PlatformDashboard.razor` + `.razor.cs`
- [ ] Page with `@page "/beginner/platform"`
- [ ] Overview cards:
  - Active Connectors (count + health)
  - Running Functions (count + status)
  - Saved Queries (count)
  - Replication Policies (count + sync status)
- [ ] Quick actions:
  - "Add a connector"
  - "Deploy a function"
  - "Search your data"
  - "Connect to another cluster"
- [ ] Recent activity
- [ ] "What are connectors?" ConceptCard
- [ ] "What are functions?" ConceptCard

### E-6 — Platform Help Content

- [ ] Add to `help-content.json`:
  - "Connector" — source vs sink, common use cases
  - "Source Connector" — bringing data into Beep Streaming
  - "Sink Connector" — sending data out of Beep Streaming
  - "Stream Function" — processing messages in real-time
  - "Filter Function" — selecting specific messages
  - "Transform Function" — changing message format
  - "Aggregate Function" — combining messages
  - "BeepQL" — query language for streaming data
  - "Geo-Replication" — replicating data across clusters
  - "Replication Policy" — rules for what and how to replicate

---

## Target File List

| File | Project | Action |
|------|---------|--------|
| `Components/Wizards/Platform/CreateConnectorWizard.razor` | Web.Web | Create |
| `Components/Wizards/Platform/CreateConnectorWizard.razor.cs` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/ConnectorTypeStep.razor` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/ConnectorConfigStep.razor` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/ConnectorMappingStep.razor` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/ConnectorReviewStep.razor` | Web.Web | Create |
| `Components/Wizards/Platform/DeployFunctionWizard.razor` | Web.Web | Create |
| `Components/Wizards/Platform/DeployFunctionWizard.razor.cs` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/FunctionTypeStep.razor` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/FunctionIOStep.razor` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/FunctionLogicStep.razor` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/FunctionReviewStep.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Platform/BeginnerBeepQL.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Platform/BeginnerBeepQL.razor.cs` | Web.Web | Create |
| `Components/Wizards/Platform/SetupGeoReplicationWizard.razor` | Web.Web | Create |
| `Components/Wizards/Platform/SetupGeoReplicationWizard.razor.cs` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/GeoRepPurposeStep.razor` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/GeoRepClusterStep.razor` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/GeoRepRulesStep.razor` | Web.Web | Create |
| `Components/Wizards/Platform/Steps/GeoRepReviewStep.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Platform/PlatformDashboard.razor` | Web.Web | Create |
| `Components/Pages/Beginner/Platform/PlatformDashboard.razor.cs` | Web.Web | Create |
| `Data/HelpContent/help-content.json` | Web.Web | Edit — add platform entries |

---

## Verification Criteria

1. Create Connector wizard supports all connector types
2. Connection test works before creating connector
3. Deploy Function wizard builds filter/transform/aggregate logic visually
4. Beginner BeepQL generates queries from visual builder
5. BeepQL code view shows generated query
6. Geo-Replication wizard validates remote cluster connection
7. Platform dashboard shows all platform features
8. All wizards have review steps with summaries
9. Help tooltips explain platform concepts
10. Advanced Options toggles reveal full configuration

---

*Last updated: 2026-05-02*
