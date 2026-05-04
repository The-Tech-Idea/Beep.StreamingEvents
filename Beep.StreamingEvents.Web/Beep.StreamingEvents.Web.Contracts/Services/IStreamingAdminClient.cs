using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using TheTechIdea.Beep.StreamandEvents.Security;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Contracts.Services;

/// <summary>Typed HTTP client interface for all streaming-admin API calls.</summary>
public interface IStreamingAdminClient
{
    // ── Capability Discovery ─────────────────────────────────────────────
    Task<OperationResult<IReadOnlyList<AdminCapabilityDto>>> GetCapabilitiesAsync(CancellationToken ct = default);
    Task<OperationResult<MetricHistoryDto>>                  GetMetricHistoryAsync(MetricHistoryQueryDto query, CancellationToken ct = default);

    // ── Cluster ────────────────────────────────────────────────────────────
    Task<OperationResult<ClusterSummaryDto>> GetClusterSummaryAsync(CancellationToken ct = default);
    Task<OperationResult<ClusterConfigDto>>  GetClusterConfigAsync(CancellationToken ct = default);
    Task<OperationResult<ClusterConfigDto>>  UpdateClusterConfigAsync(ClusterConfigUpdateDto config, CancellationToken ct = default);

    // ── Nodes (admin) ─────────────────────────────────────────────────────
    Task<OperationResult<IReadOnlyList<NodeSummaryDto>>> GetNodesAsync(CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<NodeHealthDto>>>  GetNodeHealthAsync(CancellationToken ct = default);
    Task<OperationResult<NodeDiscoveryResult>>           DiscoverNodesAsync(NodeDiscoveryRequest request, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>               AdminRegisterNodeAsync(NodeSpec spec, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>               AdminUpdateNodeAsync(string nodeId, NodeSpec spec, CancellationToken ct = default);
    Task<OperationResult<bool>>                          AdminRemoveNodeAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>               AdminDecommissionLiveNodeAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>               AdminRestartLiveNodeAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>               AdminReassignNodePartitionsAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>               AdminSetNodeRoleAsync(string nodeId, string role, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>               AdminSetNodeStorageAsync(string nodeId, string provider, IReadOnlyDictionary<string, string> storageConfig, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>               AdminAssignNodeToClusterAsync(string nodeId, IReadOnlyList<string> seeds, int replicationFactor = 1, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>               AdminRemoveNodeFromClusterAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<BeepStreamConfigFile?>>         AdminGetNodeConfigAsync(string nodeId, CancellationToken ct = default);
    Task<OperationResult<NodeAdminResult>>               AdminSaveNodeConfigAsync(string nodeId, BeepStreamConfigFile config, CancellationToken ct = default);
    Task<OperationResult<int>>                           SeedTopicsAsync(IReadOnlyList<string> topics, int partitionCount = 1, CancellationToken ct = default);

    // ── Topics ─────────────────────────────────────────────────────────────
    Task<OperationResult<PagedResult<TopicSummaryDto>>> GetTopicsAsync(int page = 1, int pageSize = 25, string? search = null, CancellationToken ct = default);
    Task<OperationResult<TopicDetailDto>>               GetTopicDetailAsync(string topicName, CancellationToken ct = default);
    Task<OperationResult<TopicDetailDto>>               CreateTopicAsync(TopicCreateViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                         DeleteTopicAsync(string topicName, CancellationToken ct = default);
    Task<OperationResult<bool>>                         UpdateTopicConfigAsync(string topicName, Dictionary<string, string> config, CancellationToken ct = default);

    // ── Consumers ──────────────────────────────────────────────────────────
    Task<OperationResult<PagedResult<ConsumerGroupSummaryDto>>> GetConsumerGroupsAsync(int page = 1, int pageSize = 25, string? search = null, string? stateFilter = null, CancellationToken ct = default);
    Task<OperationResult<ConsumerGroupDetailDto>>               GetConsumerGroupDetailAsync(string groupId, CancellationToken ct = default);
    Task<OperationResult<ConsumerGroupLagDetailDto>>            GetConsumerGroupLagDetailAsync(string groupId, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 ResetOffsetAsync(string groupId, ResetOffsetViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 DeleteConsumerGroupAsync(string groupId, CancellationToken ct = default);

    // ── Messages ───────────────────────────────────────────────────────────
    Task<OperationResult<PagedResult<MessageDto>>> GetMessagesAsync(string topicName, MessageFilterViewModel filter, CancellationToken ct = default);
    Task<OperationResult<bool>>                    ProduceMessageAsync(ProduceMessageViewModel vm, CancellationToken ct = default);

    // ── Reliability — DLQ ──────────────────────────────────────────────────
    Task<OperationResult<PagedResult<DlqEntryDto>>> GetDlqEntriesAsync(int page = 1, int pageSize = 25, CancellationToken ct = default);
    Task<OperationResult<bool>>                     ReplayDlqEntryAsync(Guid entryId, CancellationToken ct = default);
    Task<OperationResult<bool>>                     PurgeDlqAsync(CancellationToken ct = default);

    // ── Reliability — Sagas ────────────────────────────────────────────────
    Task<OperationResult<PagedResult<SagaInstanceDto>>> GetSagaInstancesAsync(int page = 1, int pageSize = 25, CancellationToken ct = default);
    Task<OperationResult<SagaInstanceDto>>              GetSagaDetailAsync(Guid sagaId, CancellationToken ct = default);
    Task<OperationResult<bool>>                         CompensateSagaAsync(Guid sagaId, CancellationToken ct = default);

    // ── Reliability — Outbox ───────────────────────────────────────────────
    Task<OperationResult<PagedResult<OutboxEntryDto>>> GetOutboxEntriesAsync(int page = 1, int pageSize = 25, CancellationToken ct = default);

    // ── Schema ─────────────────────────────────────────────────────────────
    Task<OperationResult<PagedResult<SchemaDto>>>    GetSchemasAsync(int page = 1, int pageSize = 25, CancellationToken ct = default);
    Task<OperationResult<SchemaDto>>                 GetSchemaDetailAsync(string subject, int version, CancellationToken ct = default);
    Task<OperationResult<SchemaDto>>                 RegisterSchemaAsync(SchemaRegisterViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                      DeleteSchemaAsync(string subject, int version, CancellationToken ct = default);
    Task<OperationResult<SchemaValidationResultDto>> ValidateSchemaAsync(SchemaRegisterViewModel vm, CancellationToken ct = default);

    // ── Tenants ────────────────────────────────────────────────────────────
    Task<OperationResult<PagedResult<TenantDto>>> GetTenantsAsync(int page = 1, int pageSize = 25, CancellationToken ct = default);
    Task<OperationResult<TenantDto>>              GetTenantDetailAsync(string tenantId, CancellationToken ct = default);
    Task<OperationResult<TenantDto>>              CreateTenantAsync(TenantCreateViewModel vm, CancellationToken ct = default);
    Task<OperationResult<TenantDto>>              UpdateTenantAsync(string tenantId, TenantCreateViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                   DeleteTenantAsync(string tenantId, CancellationToken ct = default);
    Task<OperationResult<bool>>                   SuspendTenantAsync(string tenantId, string reason, CancellationToken ct = default);
    Task<OperationResult<bool>>                   ActivateTenantAsync(string tenantId, CancellationToken ct = default);

    // ── Metrics ────────────────────────────────────────────────────────────
    Task<OperationResult<IReadOnlyList<StreamMetricDto>>>            GetCurrentMetricsAsync(CancellationToken ct = default);
    Task<OperationResult<Dictionary<string, MetricSeriesDto>>>       GetMetricSeriesAsync(IEnumerable<string> metricNames, CancellationToken ct = default);

    // ── Storage ────────────────────────────────────────────────────────────
    Task<OperationResult<IReadOnlyList<StorageProviderDto>>> GetStorageProvidersAsync(CancellationToken ct = default);
    Task<OperationResult<RetentionMetricsDto>>              GetRetentionMetricsAsync(CancellationToken ct = default);
    Task<OperationResult<bool>>                              TriggerCompactionAsync(string topicName, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<SegmentInfoDto>>>     GetPartitionSegmentsAsync(string topic, int partition, CancellationToken ct = default);
    Task<OperationResult<bool>>                              DeleteOldSegmentsAsync(string topic, int partition, CancellationToken ct = default);
    Task<OperationResult<bool>>                              SwitchStorageProviderAsync(SwitchStorageProviderViewModel vm, CancellationToken ct = default);
    Task<OperationResult<MigrationProgressDto>>              StartStorageMigrationAsync(StorageMigrationViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                              AbortStorageMigrationAsync(string migrationId, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<BackupInfoDto>>>      GetBackupHistoryAsync(CancellationToken ct = default);
    Task<OperationResult<BackupInfoDto>>                     StartBackupAsync(BackupRequestViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                              RestoreBackupAsync(RestoreRequestViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                              DeleteBackupAsync(string backupId, CancellationToken ct = default);

    // ── Alerts ─────────────────────────────────────────────────────────────
    Task<OperationResult<IReadOnlyList<AlertRuleDto>>> GetAlertRulesAsync(CancellationToken ct = default);
    Task<OperationResult<AlertRuleDto>>                CreateAlertRuleAsync(AlertRuleCreateViewModel vm, CancellationToken ct = default);
    Task<OperationResult<AlertRuleDto>>                ToggleAlertMuteAsync(string ruleId, CancellationToken ct = default);

    // ── Security ───────────────────────────────────────────────────────────
    Task<OperationResult<AuthConfigDto>>                   GetAuthConfigAsync(CancellationToken ct = default);
    Task<OperationResult<bool>>                            UpdateAuthConfigAsync(AuthConfigDto config, CancellationToken ct = default);
    Task<OperationResult<bool>>                            TestAuthConnectionAsync(CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<UserAssignmentDto>>> GetUsersAsync(CancellationToken ct = default);
    Task<OperationResult<bool>>                            AssignUserRoleAsync(UserAssignmentModel model, CancellationToken ct = default);
    Task<OperationResult<bool>>                            RevokeUserAccessAsync(string principalId, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<ApiKeyDto>>>        GetApiKeysAsync(CancellationToken ct = default);
    Task<OperationResult<GenerateApiKeyResultDto>>         GenerateApiKeyAsync(GenerateApiKeyModel model, CancellationToken ct = default);
    Task<OperationResult<bool>>                            RevokeApiKeyAsync(string keyId, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<AuditLogEntryDto>>> GetAuditLogsAsync(AuditLogFilter filter, int page, int pageSize, CancellationToken ct = default);
    Task<OperationResult<int>>                             GetAuditLogTotalCountAsync(AuditLogFilter? filter = null, CancellationToken ct = default);

    // ── Connectors ─────────────────────────────────────────────────────────
    Task<OperationResult<IReadOnlyList<ConnectorSummaryDto>>> ListConnectorsAsync(CancellationToken ct = default);
    Task<OperationResult<ConnectorDetailDto>>                 GetConnectorStatusAsync(string name, CancellationToken ct = default);
    Task<OperationResult<ConnectorDetailDto>>                 CreateConnectorAsync(CreateConnectorViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                               DeleteConnectorAsync(string name, CancellationToken ct = default);
    Task<OperationResult<bool>>                               PauseConnectorAsync(string name, CancellationToken ct = default);
    Task<OperationResult<bool>>                               ResumeConnectorAsync(string name, CancellationToken ct = default);
    Task<OperationResult<bool>>                               RestartConnectorAsync(string name, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<ConnectorTypeDto>>>    GetConnectorTypesAsync(CancellationToken ct = default);

    // ── Geo-Replication ────────────────────────────────────────────────────
    Task<OperationResult<IReadOnlyList<RemoteClusterDto>>>    ListRemoteClustersAsync(CancellationToken ct = default);
    Task<OperationResult<RemoteClusterDto>>                   RegisterClusterAsync(RegisterClusterViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                               RemoveClusterAsync(string clusterId, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<ReplicationPolicyDto>>> ListReplicationPoliciesAsync(CancellationToken ct = default);
    Task<OperationResult<ReplicationPolicyDto>>               CreateReplicationPolicyAsync(CreateReplicationPolicyViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                               DeleteReplicationPolicyAsync(string policyName, CancellationToken ct = default);
    Task<OperationResult<ReplicationStatusDto>>               GetReplicationStatusAsync(string policyName, CancellationToken ct = default);
    Task<OperationResult<bool>>                               PauseReplicationAsync(string policyName, CancellationToken ct = default);
    Task<OperationResult<bool>>                               ResumeReplicationAsync(string policyName, CancellationToken ct = default);

    // ── KV / Object Store ──────────────────────────────────────────────────
    Task<OperationResult<IReadOnlyList<KvBucketSummaryDto>>>    ListKvBucketsAsync(CancellationToken ct = default);
    Task<OperationResult<KvBucketDetailDto>>                    CreateKvBucketAsync(CreateKvBucketViewModel vm, CancellationToken ct = default);
    Task<OperationResult<KvBucketDetailDto>>                    GetKvBucketStatusAsync(string bucketName, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 DeleteKvBucketAsync(string bucketName, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<ObjectBucketSummaryDto>>> ListObjectBucketsAsync(CancellationToken ct = default);
    Task<OperationResult<ObjectBucketDetailDto>>                CreateObjectBucketAsync(CreateObjectBucketViewModel vm, CancellationToken ct = default);
    Task<OperationResult<ObjectBucketDetailDto>>                GetObjectBucketStatusAsync(string bucketName, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 DeleteObjectBucketAsync(string bucketName, CancellationToken ct = default);

    // ── Rate Limits & Quotas ───────────────────────────────────────────────
    Task<OperationResult<RateLimitConfigDto>>                   GetRateLimitAsync(string clientId, string topic, CancellationToken ct = default);
    Task<OperationResult<RateLimitConfigDto>>                   SetRateLimitAsync(SetRateLimitViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 RemoveRateLimitAsync(string clientId, string topic, CancellationToken ct = default);
    Task<OperationResult<TenantQuotaDto>>                       GetTenantQuotaAsync(string tenantId, CancellationToken ct = default);
    Task<OperationResult<TenantQuotaDto>>                       SetTenantQuotaAsync(SetTenantQuotaViewModel vm, CancellationToken ct = default);
    Task<OperationResult<TenantUsageDto>>                       GetTenantUsageAsync(string tenantId, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<ScheduledMessageDto>>>   ListScheduledMessagesAsync(string topic, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 CancelScheduledMessageAsync(string scheduleId, CancellationToken ct = default);

    // ── BeepQL Query ───────────────────────────────────────────────────────
    Task<OperationResult<QueryResultDto>>                       ExecuteQueryAsync(string ql, CancellationToken ct = default);
    Task<OperationResult<ExecutionPlanDto>>                     ExplainQueryAsync(string ql, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<ContinuousQueryDto>>>    ListContinuousQueriesAsync(CancellationToken ct = default);
    Task<OperationResult<bool>>                                 DropContinuousQueryAsync(string name, CancellationToken ct = default);

    // ── Functions ──────────────────────────────────────────────────────────
    Task<OperationResult<IReadOnlyList<FunctionSummaryDto>>>    ListFunctionsAsync(CancellationToken ct = default);
    Task<OperationResult<FunctionDetailDto>>                    GetFunctionStatusAsync(string name, CancellationToken ct = default);
    Task<OperationResult<FunctionDetailDto>>                    DeployFunctionAsync(DeployFunctionViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 StartFunctionAsync(string name, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 StopFunctionAsync(string name, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 PauseFunctionAsync(string name, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 ResumeFunctionAsync(string name, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 DeleteFunctionAsync(string name, CancellationToken ct = default);

    // ── Encryption ─────────────────────────────────────────────────────────
    Task<OperationResult<IReadOnlyList<string>>>                ListEncryptionKeysAsync(CancellationToken ct = default);
    Task<OperationResult<bool>>                                 GenerateEncryptionKeyAsync(string keyId, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 RotateEncryptionKeyAsync(string keyId, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 DeleteEncryptionKeyAsync(string keyId, CancellationToken ct = default);
    Task<OperationResult<TopicEncryptionConfig>>                GetTopicEncryptionConfigAsync(string topic, CancellationToken ct = default);
    Task<OperationResult<bool>>                                 SetTopicEncryptionConfigAsync(string topic, TopicEncryptionConfig config, CancellationToken ct = default);
}
