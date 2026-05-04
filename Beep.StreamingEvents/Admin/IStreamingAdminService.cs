using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

/// <summary>
/// Full administrative contract for the streaming engine.
/// Every method returns <see cref="OperationResult{T}"/> so callers can distinguish
/// logical failures (e.g. 404, 501) from thrown exceptions.
/// </summary>
public interface IStreamingAdminService
{
    // ─── Phase 03 – Capability Discovery ───────────────────────────────────

    Task<OperationResult<IReadOnlyList<AdminCapabilityDto>>>      GetCapabilitiesAsync(CancellationToken ct = default);

    // ─── Phase 2 – Cluster ──────────────────────────────────────────────────

    Task<OperationResult<ClusterSummaryDto>>             GetClusterSummaryAsync(CancellationToken ct = default);
    Task<OperationResult<ClusterConfigDto>>              GetClusterConfigAsync(CancellationToken ct = default);
    Task<OperationResult<ClusterConfigDto>>              UpdateClusterConfigAsync(ClusterConfigUpdateDto config, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<NodeSummaryDto>>> GetNodesAsync(CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<NodeHealthDto>>>  GetNodeHealthAsync(CancellationToken ct = default);
    Task<OperationResult<NodeDiscoveryResult>>           DiscoverNodesAsync(NodeDiscoveryRequest request, CancellationToken ct = default);

    // ─── Phase 3 – Topics ───────────────────────────────────────────────────

    Task<OperationResult<PagedResult<TopicSummaryDto>>>  GetTopicsAsync(
        PaginationRequest pagination,
        string?           search = null,
        CancellationToken ct     = default);

    Task<OperationResult<TopicDetailDto>>   GetTopicDetailAsync(string name, CancellationToken ct = default);
    Task<OperationResult<TopicSummaryDto>>  CreateTopicAsync(TopicCreateViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>             DeleteTopicAsync(string name, CancellationToken ct = default);
    Task<OperationResult<bool>>             UpdateTopicConfigAsync(string name, Dictionary<string, string> config, CancellationToken ct = default);

    // ─── Phase 3b – Retention ───────────────────────────────────────────────

    Task<OperationResult<RetentionPolicyDto>> GetTopicRetentionAsync(string topicName, CancellationToken ct = default);
    Task<OperationResult<bool>>               SetTopicRetentionAsync(string topicName, RetentionPolicyDto policy, CancellationToken ct = default);
    Task<OperationResult<bool>>               TriggerRetentionAsync(string topicName, CancellationToken ct = default);
    Task<OperationResult<RetentionMetricsDto>> GetRetentionMetricsAsync(CancellationToken ct = default);

    // ─── Phase 4 – Consumer Groups ──────────────────────────────────────────

    Task<OperationResult<PagedResult<ConsumerGroupSummaryDto>>> GetConsumerGroupsAsync(PaginationRequest pagination, CancellationToken ct = default, string? search = null, string? stateFilter = null);
    Task<OperationResult<ConsumerGroupDetailDto>>               GetConsumerGroupDetailAsync(string groupId, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 ResetOffsetAsync(ResetOffsetViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 DeleteConsumerGroupAsync(string groupId, CancellationToken ct = default);
    Task<OperationResult<ConsumerGroupLagDetailDto>>             GetConsumerGroupLagDetailAsync(string groupId, CancellationToken ct = default);

    // ─── Phase 5 – Messages ─────────────────────────────────────────────────

    Task<OperationResult<PagedResult<MessageDto>>> GetMessagesAsync(string topic, MessageFilterViewModel filter, CancellationToken ct = default);
    Task<OperationResult<bool>>                    ProduceMessageAsync(ProduceMessageViewModel vm, CancellationToken ct = default);

    // ─── Phase 6 – DLQ / Reliability ────────────────────────────────────────

    Task<OperationResult<PagedResult<DlqEntryDto>>>    GetDlqEntriesAsync(string dlqTopic, PaginationRequest pagination, CancellationToken ct = default);
    Task<OperationResult<bool>>                        ReplayDlqEntryAsync(string dlqTopic, string entryId, CancellationToken ct = default);
    Task<OperationResult<int>>                         PurgeDlqAsync(string dlqTopic, CancellationToken ct = default);
    Task<OperationResult<PagedResult<SagaInstanceDto>>> GetSagaInstancesAsync(PaginationRequest pagination, CancellationToken ct = default);
    Task<OperationResult<SagaInstanceDto>>             GetSagaDetailAsync(string sagaId, CancellationToken ct = default);
    Task<OperationResult<bool>>                        CompensateSagaAsync(string sagaId, CancellationToken ct = default);
    Task<OperationResult<PagedResult<OutboxEntryDto>>> GetOutboxEntriesAsync(PaginationRequest pagination, CancellationToken ct = default);

    // ─── Phase 7 – Schemas ──────────────────────────────────────────────────

    Task<OperationResult<PagedResult<SchemaDto>>>     GetSchemasAsync(PaginationRequest pagination, CancellationToken ct = default);
    Task<OperationResult<SchemaDto>>                  GetSchemaDetailAsync(string subject, CancellationToken ct = default);
    Task<OperationResult<SchemaDto>>                  RegisterSchemaAsync(SchemaRegisterViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                       DeleteSchemaAsync(string subject, CancellationToken ct = default);
    Task<OperationResult<SchemaValidationResultDto>>  ValidateSchemaAsync(SchemaRegisterViewModel vm, CancellationToken ct = default);

    // ─── Phase 8 – Tenants ──────────────────────────────────────────────────

    Task<OperationResult<PagedResult<TenantDto>>> GetTenantsAsync(PaginationRequest pagination, CancellationToken ct = default);
    Task<OperationResult<TenantDto>>              CreateTenantAsync(TenantCreateViewModel vm, CancellationToken ct = default);
    Task<OperationResult<TenantDto>>              UpdateTenantAsync(string tenantId, TenantCreateViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                   DeleteTenantAsync(string tenantId, CancellationToken ct = default);
    Task<OperationResult<TenantDto>>              GetTenantDetailAsync(string tenantId, CancellationToken ct = default);
    Task<OperationResult<bool>>                   SuspendTenantAsync(string tenantId, string reason, CancellationToken ct = default);
    Task<OperationResult<bool>>                   ActivateTenantAsync(string tenantId, CancellationToken ct = default);
    Task<OperationResult<bool>>                   RetireTenantAsync(string tenantId, Action<int, string?>? stepCallback = null, CancellationToken ct = default);
    IAsyncEnumerable<TenantStreamEvent>           StreamTenantEventsAsync(CancellationToken ct = default);

    // ─── Phase 9 – Metrics ──────────────────────────────────────────────────

    Task<OperationResult<IReadOnlyList<StreamMetricDto>>> GetCurrentMetricsAsync(CancellationToken ct = default);
    Task<OperationResult<MetricSeriesDto>>                GetMetricSeriesAsync(string metricName, CancellationToken ct = default);

    // ─── Phase 10 – Storage ─────────────────────────────────────────────────

    Task<OperationResult<IReadOnlyList<StorageProviderDto>>>  GetStorageProvidersAsync(CancellationToken ct = default);
    Task<OperationResult<bool>>                               TriggerCompactionAsync(CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<SegmentInfoDto>>>      GetPartitionSegmentsAsync(string topic, int partition, CancellationToken ct = default);
    Task<OperationResult<bool>>                               DeleteOldSegmentsAsync(string topic, int partition, CancellationToken ct = default);
    Task<OperationResult<bool>>                               SwitchStorageProviderAsync(SwitchStorageProviderViewModel vm, CancellationToken ct = default);
    Task<OperationResult<MigrationProgressDto>>               StartStorageMigrationAsync(StorageMigrationViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                               AbortStorageMigrationAsync(string migrationId, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<BackupInfoDto>>>       GetBackupHistoryAsync(CancellationToken ct = default);
    Task<OperationResult<BackupInfoDto>>                      StartBackupAsync(BackupRequestViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                               RestoreBackupAsync(RestoreRequestViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                               DeleteBackupAsync(string backupId, CancellationToken ct = default);
    Task<OperationResult<MigrationVerificationDto>>            VerifyMigrationAsync(string migrationId, CancellationToken ct = default);

    // ─── Phase 10b – Tiered Storage ─────────────────────────────────────────

    Task<OperationResult<TierDistributionDto>>                GetTierDistributionAsync(string topicName, CancellationToken ct = default);
    Task<OperationResult<TierMigrationStatusDto>>             GetTierMigrationStatusAsync(CancellationToken ct = default);
    Task<OperationResult<bool>>                               TriggerTierMigrationAsync(CancellationToken ct = default);
    Task<OperationResult<TierOverviewDto>>                     GetTierOverviewAsync(CancellationToken ct = default);

    // ─── Phase 4b – Connectors ─────────────────────────────────────────────

    Task<OperationResult<IReadOnlyList<ConnectorSummaryDto>>> ListConnectorsAsync(CancellationToken ct = default);
    Task<OperationResult<ConnectorDetailDto>>                 GetConnectorStatusAsync(string connectorName, CancellationToken ct = default);
    Task<OperationResult<ConnectorSummaryDto>>                CreateConnectorAsync(CreateConnectorViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                               DeleteConnectorAsync(string connectorName, CancellationToken ct = default);
    Task<OperationResult<bool>>                               PauseConnectorAsync(string connectorName, CancellationToken ct = default);
    Task<OperationResult<bool>>                               ResumeConnectorAsync(string connectorName, CancellationToken ct = default);
    Task<OperationResult<bool>>                               RestartConnectorAsync(string connectorName, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<ConnectorTypeDto>>>    GetConnectorTypesAsync(CancellationToken ct = default);
    Task<OperationResult<ConnectorHealthDto>>                 GetConnectorHealthAsync(CancellationToken ct = default);

    // ─── Phase 11 – Alert Rules ──────────────────────────────────────────────

    Task<OperationResult<IReadOnlyList<AlertRuleDto>>> GetAlertRulesAsync(CancellationToken ct = default);
    Task<OperationResult<AlertRuleDto>>                CreateAlertRuleAsync(AlertRuleCreateViewModel vm, CancellationToken ct = default);
    Task<OperationResult<AlertRuleDto>>                ToggleAlertMuteAsync(string ruleId, CancellationToken ct = default);

    // ─── Phase 12 – Security & Audit ────────────────────────────────────────

    Task<OperationResult<AuthConfigDto>>                    GetAuthConfigAsync(CancellationToken ct = default);
    Task<OperationResult<bool>>                             UpdateAuthConfigAsync(AuthConfigDto config, CancellationToken ct = default);
    Task<OperationResult<bool>>                             TestAuthConnectionAsync(CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<UserAssignmentDto>>> GetUsersAsync(CancellationToken ct = default);
    Task<OperationResult<bool>>                             AssignUserRoleAsync(UserAssignmentModel model, CancellationToken ct = default);
    Task<OperationResult<bool>>                             RevokeUserAccessAsync(string principalId, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<ApiKeyDto>>>         GetApiKeysAsync(CancellationToken ct = default);
    Task<OperationResult<GenerateApiKeyResultDto>>          GenerateApiKeyAsync(GenerateApiKeyModel model, CancellationToken ct = default);
    Task<OperationResult<bool>>                             RevokeApiKeyAsync(string keyId, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<AuditLogEntryDto>>>  GetAuditLogsAsync(AuditLogFilter filter, int page, int pageSize, CancellationToken ct = default);
    Task<OperationResult<int>>                              GetAuditLogTotalCountAsync(AuditLogFilter filter, CancellationToken ct = default);

    // ─── Phase 6b – Encryption Key Management ───────────────────────────────

    Task<OperationResult<IReadOnlyList<string>>>             ListEncryptionKeysAsync(CancellationToken ct = default);
    Task<OperationResult<bool>>                              GenerateEncryptionKeyAsync(string keyId, CancellationToken ct = default);
    Task<OperationResult<bool>>                              RotateEncryptionKeyAsync(string keyId, CancellationToken ct = default);
    Task<OperationResult<bool>>                              DeleteEncryptionKeyAsync(string keyId, CancellationToken ct = default);
    Task<OperationResult<TopicEncryptionConfig>>             GetTopicEncryptionConfigAsync(string topic, CancellationToken ct = default);
    Task<OperationResult<bool>>                              SetTopicEncryptionConfigAsync(string topic, TopicEncryptionConfig config, CancellationToken ct = default);

    // ─── Phase 5b – Stream Processing Functions ─────────────────────────────

    Task<OperationResult<IReadOnlyList<FunctionSummaryDto>>>  ListFunctionsAsync(CancellationToken ct = default);
    Task<OperationResult<FunctionDetailDto>>                  GetFunctionStatusAsync(string functionName, CancellationToken ct = default);
    Task<OperationResult<FunctionSummaryDto>>                 DeployFunctionAsync(DeployFunctionViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                               StartFunctionAsync(string functionName, CancellationToken ct = default);
    Task<OperationResult<bool>>                               StopFunctionAsync(string functionName, CancellationToken ct = default);
    Task<OperationResult<bool>>                               PauseFunctionAsync(string functionName, CancellationToken ct = default);
    Task<OperationResult<bool>>                               ResumeFunctionAsync(string functionName, CancellationToken ct = default);
    Task<OperationResult<bool>>                               DeleteFunctionAsync(string functionName, CancellationToken ct = default);

    // ─── Phase 3b – Subscriptions ───────────────────────────────────────────

    Task<OperationResult<IReadOnlyList<SubscriptionSummaryDto>>>  ListSubscriptionsAsync(string? topicFilter, CancellationToken ct = default);
    Task<OperationResult<SubscriptionDetailDto>>                  GetSubscriptionDetailAsync(string topic, string subscriptionName, CancellationToken ct = default);
    Task<OperationResult<SubscriptionSummaryDto>>                 CreateSubscriptionAsync(CreateSubscriptionViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   DeleteSubscriptionAsync(string topic, string subscriptionName, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   DisconnectConsumerAsync(string topic, string subscriptionName, string consumerId, CancellationToken ct = default);

    // ─── Phase 7b – Geo-Replication: Clusters ───────────────────────────────

    Task<OperationResult<IReadOnlyList<RemoteClusterDto>>>        ListRemoteClustersAsync(CancellationToken ct = default);
    Task<OperationResult<RemoteClusterDto>>                       RegisterClusterAsync(RegisterClusterViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   RemoveClusterAsync(string clusterId, CancellationToken ct = default);

    // ─── Phase 7b – Geo-Replication: Policies ───────────────────────────────

    Task<OperationResult<IReadOnlyList<ReplicationPolicyDto>>>    ListReplicationPoliciesAsync(CancellationToken ct = default);
    Task<OperationResult<ReplicationPolicyDto>>                   CreateReplicationPolicyAsync(CreateReplicationPolicyViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   DeleteReplicationPolicyAsync(string policyName, CancellationToken ct = default);

    // ─── Phase 7b – Geo-Replication: Status & Control ───────────────────────

    Task<OperationResult<ReplicationStatusDto>>                   GetReplicationStatusAsync(string policyName, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   PauseReplicationAsync(string policyName, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   ResumeReplicationAsync(string policyName, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   TriggerFailoverAsync(string policyName, CancellationToken ct = default);

    // ─── Phase 8a – Key-Value Buckets ─────────────────────────────────────── 

    Task<OperationResult<IReadOnlyList<KvBucketSummaryDto>>>      ListKvBucketsAsync(CancellationToken ct = default);
    Task<OperationResult<KvBucketDetailDto>>                      CreateKvBucketAsync(CreateKvBucketViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   DeleteKvBucketAsync(string bucketName, CancellationToken ct = default);
    Task<OperationResult<KvBucketDetailDto>>                      GetKvBucketStatusAsync(string bucketName, CancellationToken ct = default);

    // ─── Phase 8b – Object Store Buckets ──────────────────────────────────── 

    Task<OperationResult<IReadOnlyList<ObjectBucketSummaryDto>>>  ListObjectBucketsAsync(CancellationToken ct = default);
    Task<OperationResult<ObjectBucketDetailDto>>                  CreateObjectBucketAsync(CreateObjectBucketViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   DeleteObjectBucketAsync(string bucketName, CancellationToken ct = default);
    Task<OperationResult<ObjectBucketDetailDto>>                  GetObjectBucketStatusAsync(string bucketName, CancellationToken ct = default);

    // ─── Phase 9a – Rate Limiting ─────────────────────────────────────────── 

    Task<OperationResult<RateLimitConfigDto>>                     GetRateLimitAsync(string clientId, string topic, CancellationToken ct = default);
    Task<OperationResult<RateLimitConfigDto>>                     SetRateLimitAsync(SetRateLimitViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   RemoveRateLimitAsync(string clientId, string topic, CancellationToken ct = default);

    // ─── Phase 9b – Quotas ────────────────────────────────────────────────── 

    Task<OperationResult<TenantQuotaDto>>                         GetTenantQuotaAsync(string tenantId, CancellationToken ct = default);
    Task<OperationResult<TenantQuotaDto>>                         SetTenantQuotaAsync(SetTenantQuotaViewModel vm, CancellationToken ct = default);
    Task<OperationResult<TenantUsageDto>>                         GetTenantUsageAsync(string tenantId, CancellationToken ct = default);

    // ─── Phase 9c – Message Scheduling ────────────────────────────────────── 

    Task<OperationResult<IReadOnlyList<ScheduledMessageDto>>>     ListScheduledMessagesAsync(string topic, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   CancelScheduledMessageAsync(string scheduleId, CancellationToken ct = default);

    // ─── Phase 10 – Stream Query Engine (BeepQL) ──────────────────────────

    Task<OperationResult<QueryResultDto>>                         ExecuteQueryAsync(string ql, CancellationToken ct = default);
    Task<OperationResult<ExecutionPlanDto>>                       ExplainQueryAsync(string ql, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<ContinuousQueryDto>>>      ListContinuousQueriesAsync(CancellationToken ct = default);
    Task<OperationResult<bool>>                                   DropContinuousQueryAsync(string name, CancellationToken ct = default);

    // ─── Phase 11 – KV Key-Level Admin ────────────────────────────────────

    Task<OperationResult<KvEntryDto>>                             KvGetAsync(string bucket, string key, CancellationToken ct = default);
    Task<OperationResult<KvEntryDto>>                             KvPutAsync(string bucket, string key, string value, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<string>>>                  KvListKeysAsync(string bucket, CancellationToken ct = default);

    // ─── Phase 12 – Observability, Testing & DX ─────────────────────────

    Task<OperationResult<MetricHistoryDto>>                       GetMetricHistoryAsync(MetricHistoryQueryDto query, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<string>>>                  GetAvailableMetricsAsync(CancellationToken ct = default);
    Task<OperationResult<LineageGraphDto>>                        GetLineageGraphAsync(CancellationToken ct = default);
    Task<OperationResult<LineageGraphDto>>                        GetTopicLineageAsync(string topicId, CancellationToken ct = default);
    Task<OperationResult<LineageMermaidDto>>                      GetLineageMermaidAsync(CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<AlertHistoryEntryDto>>>    GetAlertHistoryAsync(CancellationToken ct = default);
    Task<OperationResult<PlaygroundStatusDto>>                    StartPlaygroundAsync(PlaygroundStartViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                                   StopPlaygroundAsync(CancellationToken ct = default);
    Task<OperationResult<ConfigValidationResultDto>>              ValidateConfigAsync(ConfigValidationRequestDto request, CancellationToken ct = default);
    Task<OperationResult<MigrationAnalysisDto>>                   AnalyseMigrationSourceAsync(MigrationAnalyseViewModel vm, CancellationToken ct = default);

    // ─── Phase B4 – Node Administration ─────────────────────────────────

    /// <summary>
    /// Ensures each topic in <paramref name="topics"/> exists in storage,
    /// creating it with default settings if absent.  Idempotent — safe to call multiple times.
    /// </summary>
    Task<OperationResult<int>>                                    SeedTopicsAsync(IEnumerable<string> topics, int partitionCount = 1, CancellationToken ct = default);

    Task<OperationResult<NodeAdminResult>>                        AdminRegisterNodeAsync(NodeSpec spec, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>                        AdminRemoveNodeAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>                        AdminDecommissionLiveNodeAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>                        AdminRestartLiveNodeAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>                        AdminReassignNodePartitionsAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>                        AdminUpdateNodeAsync(string nodeId, NodeSpec spec, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>                        AdminSetNodeRoleAsync(string nodeId, string role, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>                        AdminSetNodeStorageAsync(string nodeId, string provider, Dictionary<string, string> storageConfig, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>                        AdminAssignNodeToClusterAsync(string nodeId, string[] seeds, int replicationFactor = 1, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>                        AdminRemoveNodeFromClusterAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<NodeAdminResult>>>         AdminCreateClusterAsync(ClusterSpec spec, CancellationToken ct = default);
    Task<OperationResult<BeepStreamConfigFile?>>                  AdminGetNodeConfigAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>                        AdminSaveNodeConfigAsync(string nodeId, BeepStreamConfigFile config, CancellationToken ct = default);

    // ─── Phase C4 – Replication ISR ─────────────────────────────────────

    Task<OperationResult<IsrStatusDto>>                           GetIsrStatusAsync(CancellationToken ct = default);
    Task<OperationResult<TopicPartitionIsrDto>>                   GetPartitionIsrAsync(string topic, int partition, CancellationToken ct = default);
}
