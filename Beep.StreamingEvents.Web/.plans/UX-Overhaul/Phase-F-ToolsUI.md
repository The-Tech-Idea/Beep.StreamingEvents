# Phase F — Tools Project Web UI

> **Goal**: Create a web interface for the Tools project, exposing migration, diagnostics, and import/export capabilities through beginner-friendly wizards.  
> **Output**: Web pages for Kafka Migration Assistant, system diagnostics, and data import/export.  
> **Depends on**: Phase A (UX Architecture), Phase C (Core Wizards)  
> **Duration**: 4-5 days

---

## TODO Checklist

### F-1 — Tools Project Enhancements

#### `Beep.StreamingEvents.Tools/DiagnosticsService.cs`
- [ ] Implement `DiagnosticsService`:
  ```csharp
  public record DiagnosticResult
  {
      public string Category { get; init; }
      public string Check { get; init; }
      public DiagnosticStatus Status { get; init; } // Pass, Warning, Fail
      public string Message { get; init; }
      public string? Recommendation { get; init; }
  }

  public enum DiagnosticStatus { Pass, Warning, Fail }

  public interface IDiagnosticsService
  {
      Task<IEnumerable<DiagnosticResult>> RunAllChecksAsync(CancellationToken ct = default);
      Task<IEnumerable<DiagnosticResult>> RunCategoryAsync(string category, CancellationToken ct = default);
  }
  ```
- [ ] Diagnostic checks:
  - **Storage**: Disk space, file permissions, storage provider health
  - **Memory**: Heap usage, GC pressure
  - **Network**: Port availability, DNS resolution, latency
  - **Cluster**: Node connectivity, replication status, leader election
  - **Security**: Auth configuration, API key validity, certificate expiry
  - **Performance**: Publish latency, consume latency, throughput

#### `Beep.StreamingEvents.Tools/ImportExportService.cs`
- [ ] Implement `ImportExportService`:
  ```csharp
  public interface IImportExportService
  {
      Task<string> ExportClusterConfigAsync(ExportOptions options, CancellationToken ct = default);
      Task<ImportResult> ImportClusterConfigAsync(string configJson, ImportOptions options, CancellationToken ct = default);
      Task<string> ExportTopicDataAsync(string topicName, ExportDataOptions options, CancellationToken ct = default);
      Task<ImportResult> ImportTopicDataAsync(string topicName, string dataJson, ImportDataOptions options, CancellationToken ct = default);
  }

  public record ExportOptions { bool IncludeTopics, bool IncludeConsumers, bool IncludeSchemas, bool IncludeConnectors };
  public record ImportOptions { bool DryRun, bool OverwriteExisting };
  public record ImportResult { int SuccessCount, int FailureCount, IEnumerable<string> Errors };
  ```

#### `Beep.StreamingEvents.Tools/ToolsContracts/MigrationDtos.cs`
- [ ] Define migration DTOs:
  ```csharp
  public record KafkaConnectionConfig
  {
      public string BootstrapServers { get; init; }
      public string? SaslUsername { get; init; }
      public string? SaslPassword { get; init; }
      public string? SecurityProtocol { get; init; }
  }

  public record MigrationAnalysisResult
  {
      public IEnumerable<TopicInfo> Topics { get; init; }
      public IEnumerable<ConsumerGroupInfo> ConsumerGroups { get; init; }
      public long TotalMessages { get; init; }
      public long EstimatedDataSizeBytes { get; init; }
  }

  public record MigrationPlan
  {
      public IEnumerable<MigrationStep> Steps { get; init; }
      public long EstimatedDurationMinutes { get; init; }
  }

  public record MigrationStep
  {
      public string Description { get; init; }
      public string TopicName { get; init; }
      public MigrationStepType Type { get; init; }
      public long EstimatedDurationSeconds { get; init; }
  }

  public enum MigrationStepType { CreateTopic, TransferData, MigrateConsumerGroup }

  public record MigrationStatus
  {
      public bool IsRunning { get; init; }
      public int CurrentStep { get; init; }
      public int TotalSteps { get; init; }
      public double ProgressPercent { get; init; }
      public string? CurrentMessage { get; init; }
      public long MessagesTransferred { get; init; }
  }
  ```

#### `Beep.StreamingEvents.Tools/ToolsContracts/DiagnosticsDtos.cs`
- [ ] Define diagnostics DTOs (matching `DiagnosticsService`)

#### `Beep.StreamingEvents.Tools/ToolsContracts/ImportExportDtos.cs`
- [ ] Define import/export DTOs

### F-2 — Tools API Endpoints

#### `Beep.StreamingEvents.Web.ApiService/Endpoints/ToolsEndpoints.cs`
- [ ] Migration endpoints:
  - `POST /api/v1/tools/migration/analyze` — Analyze Kafka cluster
  - `POST /api/v1/tools/migration/plan` — Generate migration plan
  - `POST /api/v1/tools/migration/execute` — Start migration
  - `GET /api/v1/tools/migration/status` — Get migration status
  - `POST /api/v1/tools/migration/cancel` — Cancel migration
- [ ] Diagnostics endpoints:
  - `GET /api/v1/tools/diagnostics` — Run all checks
  - `GET /api/v1/tools/diagnostics/{category}` — Run category checks
- [ ] Import/Export endpoints:
  - `POST /api/v1/tools/export/config` — Export cluster config
  - `POST /api/v1/tools/export/data/{topic}` — Export topic data
  - `POST /api/v1/tools/import/config` — Import cluster config
  - `POST /api/v1/tools/import/data/{topic}` — Import topic data

#### `Beep.StreamingEvents.Web.ApiService/Program.cs`
- [ ] Register new services:
  ```csharp
  builder.Services.AddScoped<IDiagnosticsService, DiagnosticsService>();
  builder.Services.AddScoped<IImportExportService, ImportExportService>();
  ```
- [ ] Map tools endpoints:
  ```csharp
  app.MapToolsEndpoints();
  ```

### F-3 — Kafka Migration Wizard

#### `Components/Wizards/Tools/KafkaMigrationWizard.razor` + `.razor.cs`
- [ ] 5-step wizard:

**Step 1: Connect to Kafka**
- [ ] Connection form:
  - Bootstrap servers (comma-separated)
  - Authentication type selector:
    - None
    - SASL/PLAIN (username + password)
    - SASL/SCRAM
    - SSL (certificate upload)
  - "Test Connection" button with real-time feedback
- [ ] HelpTooltip: "Bootstrap servers are the entry points to your Kafka cluster"
- [ ] AdvancedOptionsToggle reveals:
  - Security protocol (PLAINTEXT, SSL, SASL_PLAINTEXT, SASL_SSL)
  - Custom properties

**Step 2: Analyze Cluster**
- [ ] "Analyze" button triggers API call
- [ ] Results display:
  - Topics found (count + list)
  - Consumer groups found (count + list)
  - Total messages (approximate)
  - Estimated data size
  - Estimated migration time
- [ ] Checkboxes to select what to migrate:
  - "Migrate all topics" (default)
  - Individual topic selection
  - "Migrate consumer groups" (toggle)

**Step 3: Review Migration Plan**
- [ ] Step-by-step plan:
  - Create topics in Beep Streaming
  - Transfer data (per topic with estimated time)
  - Migrate consumer groups
- [ ] Visual timeline
- [ ] "Edit plan" link (AdvancedOptionsToggle)
- [ ] Dry run toggle

**Step 4: Execute Migration**
- [ ] "Start Migration" button
- [ ] Live progress:
  - Progress bar with percentage
  - Current step description
  - Messages transferred counter
  - Estimated time remaining
  - Live log feed (scrolling)
- [ ] Pause/Resume/Cancel buttons
- [ ] Error handling with retry option

**Step 5: Migration Complete**
- [ ] Summary:
  - Topics migrated
  - Consumer groups migrated
  - Total messages transferred
  - Duration
- [ ] Verification checklist:
  - "All topics created" ✓
  - "All data transferred" ✓
  - "Consumer groups migrated" ✓
- [ ] "View migrated topics" link
- [ ] "Download migration report" button

#### `Components/Wizards/Tools/Steps/MigrationConnectStep.razor`
- [ ] Step 1 implementation

#### `Components/Wizards/Tools/Steps/MigrationAnalyzeStep.razor`
- [ ] Step 2 implementation

#### `Components/Wizards/Tools/Steps/MigrationPlanStep.razor`
- [ ] Step 3 implementation

#### `Components/Wizards/Tools/Steps/MigrationExecuteStep.razor`
- [ ] Step 4 implementation

#### `Components/Wizards/Tools/Steps/MigrationCompleteStep.razor`
- [ ] Step 5 implementation

### F-4 — Diagnostics Page

#### `Components/Pages/Tools/DiagnosticsPage.razor` + `.razor.cs`
- [ ] Page with `@page "/tools/diagnostics"`
- [ ] "Run Diagnostics" button
- [ ] Results display:
  - Category sections:
    - Storage (disk, permissions, health)
    - Memory (heap, GC)
    - Network (ports, DNS, latency)
    - Cluster (connectivity, replication)
    - Security (auth, certificates)
    - Performance (latency, throughput)
  - Each check shows:
    - Status icon (✓ pass, ⚠ warning, ✗ fail)
    - Check name
    - Details message
    - Recommendation (if warning/fail)
- [ ] Summary bar:
  - Total checks passed/warning/failed
  - Overall health score
- [ ] "Export Report" button (JSON/PDF)
- [ ] Auto-refresh option
- [ ] Advanced view: raw diagnostic data (JSON)

### F-5 — Import/Export Page

#### `Components/Pages/Tools/ImportExportPage.razor` + `.razor.cs`
- [ ] Page with `@page "/tools/import-export"`
- [ ] Two tabs: Export, Import

**Export Tab**:
- [ ] "What do you want to export?" selector:
  - Cluster configuration (all settings)
  - Topic data (messages from a topic)
  - Schema registry
  - Connector configurations
- [ ] Export options form:
  - For cluster config: checkboxes for what to include
  - For topic data: topic selector, message count limit, time range
- [ ] "Export" button
- [ ] Download link when ready
- [ ] Export history (last 5 exports)

**Import Tab**:
- [ ] File upload area (drag & drop)
- [ ] "What are you importing?" selector:
  - Cluster configuration
  - Topic data
- [ ] Import options:
  - Dry run (validate without applying)
  - Overwrite existing (toggle)
  - Conflict resolution (skip, overwrite, merge)
- [ ] "Preview" button (shows what will be imported)
- [ ] "Import" button
- [ ] Progress indicator during import
- [ ] Results: success/failure count, errors

### F-6 — Tools Navigation Integration

- [ ] Add "Tools" section to Advanced mode navigation:
  ```
  🔧  TOOLS
      Migration Assistant
      Diagnostics
      Import / Export
  ```
- [ ] Add "Tools" link to Beginner mode navigation (simplified):
  ```
  🔧  Tools
      Migrate from Kafka
      Check System Health
  ```
- [ ] Update `NavConstants.cs`:
  ```csharp
  public const string ToolsMigration = "/tools/migration";
  public const string ToolsDiagnostics = "/tools/diagnostics";
  public const string ToolsImportExport = "/tools/import-export";
  ```

### F-7 — Tools Fluxor State

#### `Store/Tools/ToolsState.cs`
- [ ] State:
  - `MigrationStatus` (current migration state)
  - `DiagnosticsResult` (last diagnostics run)
  - `IsRunningDiagnostics` (bool)
  - `IsMigrating` (bool)

#### `Store/Tools/ToolsActions.cs`
- [ ] Actions:
  - `StartMigrationAction`
  - `UpdateMigrationStatusAction`
  - `CompleteMigrationAction`
  - `CancelMigrationAction`
  - `RunDiagnosticsAction`
  - `DiagnosticsCompleteAction`

#### `Store/Tools/ToolsReducers.cs`
- [ ] Handle all tools actions

#### `Store/Tools/ToolsEffects.cs`
- [ ] Effects:
  - Call migration API endpoints
  - Call diagnostics API endpoints
  - Poll migration status during execution

---

## Target File List

| File | Project | Action |
|------|---------|--------|
| `DiagnosticsService.cs` | Tools | Create |
| `ImportExportService.cs` | Tools | Create |
| `ToolsContracts/MigrationDtos.cs` | Tools | Create |
| `ToolsContracts/DiagnosticsDtos.cs` | Tools | Create |
| `ToolsContracts/ImportExportDtos.cs` | Tools | Create |
| `Endpoints/ToolsEndpoints.cs` | ApiService | Create |
| `Components/Wizards/Tools/KafkaMigrationWizard.razor` | Web.Web | Create |
| `Components/Wizards/Tools/KafkaMigrationWizard.razor.cs` | Web.Web | Create |
| `Components/Wizards/Tools/Steps/MigrationConnectStep.razor` | Web.Web | Create |
| `Components/Wizards/Tools/Steps/MigrationAnalyzeStep.razor` | Web.Web | Create |
| `Components/Wizards/Tools/Steps/MigrationPlanStep.razor` | Web.Web | Create |
| `Components/Wizards/Tools/Steps/MigrationExecuteStep.razor` | Web.Web | Create |
| `Components/Wizards/Tools/Steps/MigrationCompleteStep.razor` | Web.Web | Create |
| `Components/Pages/Tools/DiagnosticsPage.razor` | Web.Web | Create |
| `Components/Pages/Tools/DiagnosticsPage.razor.cs` | Web.Web | Create |
| `Components/Pages/Tools/ImportExportPage.razor` | Web.Web | Create |
| `Components/Pages/Tools/ImportExportPage.razor.cs` | Web.Web | Create |
| `Store/Tools/ToolsState.cs` | Web.Web | Create |
| `Store/Tools/ToolsActions.cs` | Web.Web | Create |
| `Store/Tools/ToolsReducers.cs` | Web.Web | Create |
| `Store/Tools/ToolsEffects.cs` | Web.Web | Create |
| `Constants/NavConstants.cs` | Web.Web | Edit — add tools routes |

---

## Verification Criteria

1. Diagnostics service runs all checks and returns results
2. Diagnostics page displays results with status icons
3. Export generates downloadable config/data files
4. Import validates and applies uploaded files
5. Migration wizard connects to Kafka cluster (placeholder for Confluent.Kafka)
6. Migration analysis returns topic/consumer group counts
7. Migration plan generates step-by-step plan
8. Migration execution shows live progress
9. Migration can be paused/cancelled
10. Tools section appears in both Beginner and Advanced navigation
11. All tools API endpoints return correct responses

---

*Last updated: 2026-05-02*
