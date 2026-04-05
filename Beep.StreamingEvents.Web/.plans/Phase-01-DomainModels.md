# Phase 01 — Domain Models & Core DTO References

> **Goal**: Verify all core DTOs are accessible, map web-only ViewModels, and confirm the shared contract surface.
> All DTOs already exist in `TheTechIdea.Beep.StreamandEvents.Admin.Dtos` — this phase references them, not recreates them.
> `OperationResult<T>` and `PagedResult<T>` already exist in the core framework.  
> **Output**: Web project compiles with full DTO access. Web-only ViewModels created for forms.  
> **Depends on**: Phase 00 (project references in place).

---

## R3 Alignment — What Already Exists

### Core DTOs (`TheTechIdea.Beep.StreamandEvents.Admin.Dtos`)
**DO NOT recreate these. Add `<ProjectReference>` to core and `using` them directly.**

| Core DTO File | Contains |
|---|---|
| `ClusterDtos.cs` | `ClusterSummaryDto`, `NodeSummaryDto`, `NodeDetailDto` |
| `TopicDtos.cs` | `TopicSummaryDto`, `TopicDetailDto`, `PartitionInfoDto`, `CreateTopicDto`, `TopicConfigDto` |
| `ConsumerDtos.cs` | `ConsumerGroupSummaryDto`, `ConsumerGroupDetailDto`, `ConsumerMemberDto`, `PartitionLagDto`, `ResetOffsetDto` |
| `MessageDtos.cs` | `MessageDto`, `MessageFilterDto`, `ProduceMessageDto`, `MessageBatchDto` |
| `DlqDtos.cs` | `DlqEntryDto`, `DlqReplayDto`, `DlqPurgeDto` |
| `SagaDtos.cs` | `SagaInstanceDto`, `SagaStepDto` (includes `CompensationStatus` from R3 Sprint 02) |
| `OutboxDtos.cs` | `OutboxEntryDto` |
| `SchemaDtos.cs` | `SchemaDto`, `SchemaValidationResultDto`, `SchemaRegisterDto`, `SchemaCompatibilityDto` |
| `TenantDtos.cs` | `TenantDto`, `TenantCreateDto`, `TenantUpdateDto` (includes `Suspend/Activate/Retire` lifecycle) |
| `MetricsDtos.cs` | `StreamMetricDto`, `MetricSeriesDto`, `MetricDataPointDto`, `MetricHistoryQueryDto` |
| `StorageDtos.cs` | `StorageProviderDto`, `StorageStatsDto`, `TieredStorageDto` |
| `SecurityDtos.cs` | `AclDto`, `AclCreateDto`, `TokenInfoDto`, `AuthConfigDto` |
| `ConnectorDtos.cs` | `ConnectorDto`, `ConnectorCreateDto`, `ConnectorStatusDto`, `ConnectorTypeDto` |
| `ReplicationDtos.cs` | `RemoteClusterDto`, `ReplicationPolicyDto`, `FailoverDto` |
| `FunctionDtos.cs` | `StreamFunctionDto`, `FunctionDeployDto`, `FunctionStatusDto` |
| `KvStoreDtos.cs` | `KvBucketDto`, `KvEntryDto`, `ObjectBucketDto`, `ObjectEntryDto` |
| `QueryDtos.cs` | `BeepQLQueryDto`, `QueryResultDto`, `QueryExplainDto`, `ContinuousQueryDto` |
| `SubscriptionDtos.cs` | `SubscriptionDto`, `SubscriptionCreateDto` |
| `EncryptionDtos.cs` | `EncryptionKeyDto`, `KeyRotateDto`, `TopicEncryptionConfigDto` |
| `RateLimitDtos.cs` | `RateLimitConfigDto`, `QuotaUsageDto`, `ScheduledMessageDto` |
| `LineageDtos.cs` | `LineageNodeDto`, `LineageEdgeDto`, `LineageGraphDto` |

### Core Envelopes (already in `TheTechIdea.Beep.StreamandEvents.Admin`)
- `OperationResult<T>` — with `Ok()`, `Fail()`, `Success`, `Data`, `Error`, `StatusCode`
- `PagedResult<T>` — with `Items`, `TotalCount`, `Page`, `PageSize`, `TotalPages`

### Web.Contracts ViewModels (already exist)
- `MetricsSnapshotViewModel`, `EventTailEntryViewModel`, `NodeStatusViewModel`
- `MigrationProgressViewModel`, `DlqAlertViewModel`, `SchemaCompatAlertViewModel`
- `ConsumerLagUpdateViewModel`

---

## Design Rules

- **Never duplicate core DTOs** in web projects — use `using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;`
- Web-only ViewModels are `class` with mutable properties (form binding) — keep in `Web.Web/Models/ViewModels/`
- All collection properties use `IReadOnlyList<T>` or `IReadOnlyDictionary<K,V>`
- Nullable: all string properties declare nullability explicitly

---

## TODO Checklist

### 01-A — Verify Core DTO Access

- [ ] Confirm `<ProjectReference>` to `Beep.StreamingEvents.csproj` in `ApiService.csproj`
- [ ] Confirm `<ProjectReference>` to `Beep.StreamingEvents.Web.Contracts` in `Web.Web.csproj`
- [ ] Verify `using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;` compiles in ApiService
- [ ] Verify `using TheTechIdea.Beep.StreamandEvents.Admin;` (for `OperationResult<T>`, `PagedResult<T>`) compiles
- [ ] Verify all 20+ core DTO files are accessible (see table above)

### 01-B — Web-Only Form ViewModels

**Folder**: `Web.Web/Models/ViewModels/` — These are form-binding models NOT in the core.

#### `TopicCreateFormModel.cs`
- [ ] `class TopicCreateFormModel` with: `Name`, `PartitionCount = 1`, `ReplicationFactor = 1`, `Config Dictionary`
- [ ] Maps to core `CreateTopicDto` on submit

#### `ResetOffsetFormModel.cs`
- [ ] `class ResetOffsetFormModel` with: `GroupId`, `TopicName`, `ResetMode` (Earliest/Latest/ToOffset), `TargetOffset?`
- [ ] Maps to core `ResetOffsetDto`

#### `MessageFilterFormModel.cs`
- [ ] `class MessageFilterFormModel` with: `KeyContains?`, `ValueContains?`, `FromOffset?`, `FromTimestamp?`, `MaxMessages = 100`
- [ ] Maps to core `MessageFilterDto`

#### `ProduceMessageFormModel.cs`
- [ ] `class ProduceMessageFormModel` with: `TopicName`, `PartitionId?`, `Key?`, `Value`, `Headers Dictionary`
- [ ] Maps to core `ProduceMessageDto`

#### `SchemaRegisterFormModel.cs`
- [ ] `class SchemaRegisterFormModel` with: `Subject`, `Format`, `Content`, `Compatibility`
- [ ] Maps to core `SchemaRegisterDto`

#### `TenantCreateFormModel.cs`
- [ ] `class TenantCreateFormModel` with: `Name`, `Namespace`, `QuotaBytesPerSec`
- [ ] Maps to core `TenantCreateDto`

#### `ConnectorCreateFormModel.cs` (NEW — R3)
- [ ] `class ConnectorCreateFormModel` with: `Name`, `Type`, `SourceTopic`, `Config Dictionary`
- [ ] Maps to core `ConnectorCreateDto`

#### `FunctionDeployFormModel.cs` (NEW — R3)
- [ ] `class FunctionDeployFormModel` with: `Name`, `SourceTopic`, `Code`, `Runtime`
- [ ] Maps to core `FunctionDeployDto`

#### `BeepQLQueryFormModel.cs` (NEW — R3)
- [ ] `class BeepQLQueryFormModel` with: `QueryText`, `MaxResults = 100`, `ExplainMode = false`
- [ ] Maps to core `BeepQLQueryDto`

### 01-C — Mapping Extensions (Optional)

**File**: `Web.Web/Models/MappingExtensions.cs`
- [ ] `TopicCreateFormModel.ToDto()` → `CreateTopicDto`
- [ ] `ResetOffsetFormModel.ToDto()` → `ResetOffsetDto`
- [ ] `MessageFilterFormModel.ToDto()` → `MessageFilterDto`
- [ ] `ProduceMessageFormModel.ToDto()` → `ProduceMessageDto`
- [ ] `SchemaRegisterFormModel.ToDto()` → `SchemaRegisterDto`
- [ ] `TenantCreateFormModel.ToDto()` → `TenantCreateDto`
- [ ] `ConnectorCreateFormModel.ToDto()` → `ConnectorCreateDto`
- [ ] `FunctionDeployFormModel.ToDto()` → `FunctionDeployDto`

---

## Target File List

| File | Location | Action |
|------|----------|--------|
| `Models/ViewModels/TopicCreateFormModel.cs` | Web.Web | Create |
| `Models/ViewModels/ResetOffsetFormModel.cs` | Web.Web | Create |
| `Models/ViewModels/MessageFilterFormModel.cs` | Web.Web | Create |
| `Models/ViewModels/ProduceMessageFormModel.cs` | Web.Web | Create |
| `Models/ViewModels/SchemaRegisterFormModel.cs` | Web.Web | Create |
| `Models/ViewModels/TenantCreateFormModel.cs` | Web.Web | Create |
| `Models/ViewModels/ConnectorCreateFormModel.cs` | Web.Web | Create |
| `Models/ViewModels/FunctionDeployFormModel.cs` | Web.Web | Create |
| `Models/ViewModels/BeepQLQueryFormModel.cs` | Web.Web | Create |
| `Models/MappingExtensions.cs` | Web.Web | Create |

---

## Verification Criteria

1. `dotnet build Web.Web` → **0 errors** — all core DTOs resolve
2. `dotnet build ApiService` → **0 errors** — `OperationResult<T>`, `PagedResult<T>` resolve from core
3. No duplicate DTO definitions in Web.Web or ApiService
4. All ViewModels in `Beep.StreamingEvents.Web.Web.Models.ViewModels` namespace
5. `MappingExtensions.ToDto()` methods compile correctly
