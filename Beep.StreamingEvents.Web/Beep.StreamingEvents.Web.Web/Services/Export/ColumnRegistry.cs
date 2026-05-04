using System.Globalization;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.Web.Services.Export;

// ── Shared format helpers ──────────────────────────────────────────────────────
internal static class ExportFormatHelpers
{
    internal static string Ts(DateTimeOffset? dt) =>
        dt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture) ?? "—";

    internal static string TsShort(DateTimeOffset? dt) =>
        dt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? string.Empty;

    internal static string Ts(DateTime dt) =>
        dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);

    internal static string Bytes(long bytes) =>
        bytes >= 1_073_741_824 ? $"{bytes / 1_073_741_824.0:F1} GB" :
        bytes >= 1_048_576     ? $"{bytes / 1_048_576.0:F1} MB" :
        bytes >= 1_024         ? $"{bytes / 1_024.0:F1} KB" :
        $"{bytes} B";

    internal static string BytesPerSec(long bytes) =>
        bytes >= 1_048_576 ? $"{bytes / 1_048_576.0:F1} MB/s" :
        bytes >= 1_024     ? $"{bytes / 1_024.0:F1} KB/s" :
        $"{bytes} B/s";

    internal static string Uptime(TimeSpan? uptime)
    {
        if (uptime is null) return "—";
        if (uptime.Value.TotalDays >= 1)
            return $"{(int)uptime.Value.TotalDays}d {uptime.Value.Hours}h";
        if (uptime.Value.TotalHours >= 1)
            return $"{(int)uptime.Value.TotalHours}h {uptime.Value.Minutes}m";
        return $"{(int)uptime.Value.TotalMinutes}m";
    }
}

// ── Topic columns ──────────────────────────────────────────────────────────────
public static class TopicColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<TopicSummaryDto>> Columns =
    [
        new("Name", topic => topic.Name),
        new("Partitions", topic => topic.PartitionCount),
        new("Replication", topic => topic.ReplicationFactor),
        new("Messages", topic => topic.MessageCount),
        new("Size Bytes", topic => topic.TotalSizeBytes),
        new("Internal", topic => topic.IsInternal ? "Yes" : "No"),
        new("Created At", topic => topic.CreatedAt.HasValue
            ? topic.CreatedAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)
            : "Unknown"),
    ];
}

// ── Topic partition + config columns ──────────────────────────────────────────
public static class TopicPartitionColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<PartitionInfoDto>> Columns =
    [
        new("Partition", partition => partition.PartitionId),
        new("Leader", partition => partition.LeaderNodeId),
        new("Replicas", partition => string.Join(", ", partition.ReplicaNodeIds)),
        new("ISR", partition => string.Join(", ", partition.InSyncReplicaIds)),
        new("Start Offset", partition => partition.StartOffset),
        new("End Offset", partition => partition.EndOffset),
        new("Messages", partition => partition.MessageCount),
    ];

    public static readonly IReadOnlyList<TableExportColumn<KeyValuePair<string, string>>> ConfigColumns =
    [
        new("Key", entry => entry.Key),
        new("Value", entry => entry.Value),
    ];
}

// ── Node columns ───────────────────────────────────────────────────────────────
public static class NodeColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<NodeSummaryDto>> Columns =
    [
        new("Node ID",    node => node.NodeId),
        new("Role",       node => node.Role),
        new("Status",     node => node.Status),
        new("Host",       node => node.Host),
        new("Port",       node => node.Port),
        new("Storage",    node => FormatStorageProvider(node.StorageProvider)),
        new("Cluster",    GetClusterTopologySummary),
        new("Partitions", node => node.AssignedPartitionCount),
        new("CPU",        node => node.CpuPercent.HasValue ? $"{node.CpuPercent.Value.ToString("F1", CultureInfo.InvariantCulture)}%" : "—"),
        new("Memory",     node => node.MemoryPercent.HasValue ? $"{node.MemoryPercent.Value.ToString("F1", CultureInfo.InvariantCulture)}%" : "—"),
        new("Uptime",     node => ExportFormatHelpers.Uptime(node.Uptime)),
    ];

    internal static string FormatStorageProvider(string? provider)
        => string.IsNullOrWhiteSpace(provider) ? "Memory" : provider.Trim();

    internal static string GetClusterTopologySummary(NodeSummaryDto node)
        => node.ClusterSeedCount > 0
            ? $"{node.ClusterSeedCount} seed(s) / RF {Math.Max(1, node.ReplicationFactor)}"
            : "Standalone";
}

// ── Connector columns ──────────────────────────────────────────────────────────
public static class ConnectorColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<ConnectorSummaryDto>> Columns =
    [
        new("Name",             item => item.Name),
        new("Type",             item => item.Type),
        new("Direction",        item => item.Direction),
        new("Topic",            item => item.Topic),
        new("Status",           item => item.Status),
        new("Tasks",            item => item.TaskCount),
        new("Records Processed", item => item.RecordsProcessed),
        new("Records Failed",   item => item.RecordsFailed),
        new("Started At",       item => ExportFormatHelpers.Ts(item.StartedAt)),
        new("Last Activity",    item => ExportFormatHelpers.Ts(item.LastActivity)),
    ];
}

// ── Tenant columns ─────────────────────────────────────────────────────────────
public static class TenantColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<TenantDto>> Columns =
    [
        new("Tenant Id",               tenant => tenant.TenantId),
        new("Name",                    tenant => tenant.Name),
        new("Namespace",               tenant => tenant.Namespace),
        new("Status",                  GetStatusText),
        new("Tier",                    tenant => tenant.Tier),
        new("Assigned Topics",         tenant => tenant.AssignedTopicCount),
        new("Current Usage Bytes/Sec", tenant => tenant.CurrentUsageBytesPerSec),
        new("Quota Bytes/Sec",         tenant => tenant.QuotaBytesPerSec),
        new("Registered At",           tenant => ExportFormatHelpers.TsShort(tenant.RegisteredAt)),
        new("Suspended At",            tenant => ExportFormatHelpers.TsShort(tenant.SuspendedAt)),
        new("Suspension Reason",       tenant => tenant.SuspensionReason),
    ];

    internal static string GetStatusText(TenantDto tenant) =>
        string.IsNullOrWhiteSpace(tenant.Status)
            ? tenant.IsActive ? "Active" : "Suspended"
            : tenant.Status;
}

// ── Alert rule columns ─────────────────────────────────────────────────────────
public static class AlertRuleColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<AlertRuleDto>> Columns =
    [
        new("Rule ID",   rule => rule.RuleId),
        new("Name",      rule => rule.Name),
        new("Metric",    rule => rule.Metric),
        new("Operator",  rule => rule.Operator),
        new("Threshold", rule => rule.Threshold),
        new("Duration",  rule => rule.Duration),
        new("Severity",  rule => rule.Severity),
        new("Status",    rule => rule.IsMuted ? "Muted" : "Active"),
        new("Last Fired", rule => rule.LastFired.HasValue
            ? rule.LastFired.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)
            : "Never"),
    ];
}

// ── DLQ columns ────────────────────────────────────────────────────────────────
public static class DlqColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<DlqEntryDto>> Columns =
    [
        new("Entry ID",          item => item.EntryId),
        new("Topic",             item => item.Topic),
        new("Error Type",        item => item.ErrorType ?? "—"),
        new("Error Message",     item => item.ErrorMessage),
        new("Retries",           item => item.RetryCount),
        new("Enqueued At",       item => ExportFormatHelpers.Ts(item.EnqueuedAt)),
        new("Original Partition", item => item.OriginalPartition),
        new("Original Offset",   item => item.OriginalOffset),
        new("Last Attempt",      item => item.LastAttemptAt.HasValue ? ExportFormatHelpers.Ts(item.LastAttemptAt) : "Never"),
    ];
}

// ── Outbox columns ─────────────────────────────────────────────────────────────
public static class OutboxColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<OutboxEntryDto>> Columns =
    [
        new("Entry ID",     item => item.EntryId),
        new("Topic",        item => item.Topic),
        new("Key",          item => item.Key ?? "—"),
        new("Queued At",    item => ExportFormatHelpers.Ts(item.QueuedAt)),
        new("Scheduled At", item => item.ScheduledAt.HasValue ? ExportFormatHelpers.Ts(item.ScheduledAt) : "—"),
        new("Status",       item => item.Status),
        new("Dispatched",   item => item.Dispatched ? "Yes" : "No"),
        new("Dispatched At", item => item.DispatchedAt.HasValue ? ExportFormatHelpers.Ts(item.DispatchedAt) : "—"),
        new("Retries",      item => item.RetryCount),
    ];
}

// ── Saga columns ───────────────────────────────────────────────────────────────
public static class SagaColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<SagaInstanceDto>> Columns =
    [
        new("Saga ID",       item => item.SagaId),
        new("Saga Type",     item => item.SagaType),
        new("Status",        item => item.Status),
        new("Current Step",  item => item.CurrentStep ?? "—"),
        new("Started",       item => ExportFormatHelpers.Ts(item.StartedAt)),
        new("Completed",     item => item.CompletedAt.HasValue ? ExportFormatHelpers.Ts(item.CompletedAt) : "—"),
        new("Failure Reason", item => item.FailureReason ?? "—"),
        new("Step Count",    item => item.Steps.Count),
    ];
}

// ── Function columns ───────────────────────────────────────────────────────────
public static class FunctionColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<FunctionSummaryDto>> Columns =
    [
        new("Name",               item => item.Name),
        new("Type",               item => item.Type),
        new("Status",             item => item.Status),
        new("Input Topic",        item => item.InputTopic),
        new("Output Topic",       item => item.OutputTopic),
        new("Parallelism",        item => item.Parallelism),
        new("Messages Processed", item => item.MessagesProcessed),
        new("Error Count",        item => item.ErrorCount),
        new("Deployed At", item => item.DeployedAt == default
            ? "Never"
            : item.DeployedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
    ];
}

// ── Geo-replication columns ────────────────────────────────────────────────────
public static class GeoReplicationColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<RemoteClusterDto>> ClusterColumns =
    [
        new("Cluster ID",          item => item.ClusterId),
        new("Endpoint",            item => item.Endpoint),
        new("Region",              item => item.Region),
        new("Role",                item => item.Role),
        new("Health",              item => item.HealthState),
        new("Last Heartbeat",      item => item.LastHeartbeat.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
        new("Last Round Trip Ms",  item => item.LastRoundTripMs?.ToString("F1", CultureInfo.InvariantCulture) ?? "—"),
        new("Consecutive Failures", item => item.ConsecutiveFailures),
    ];

    public static readonly IReadOnlyList<TableExportColumn<ReplicationPolicyDto>> PolicyColumns =
    [
        new("Policy",           item => item.PolicyName),
        new("Source Cluster",   item => item.SourceClusterId),
        new("Target Cluster",   item => item.TargetClusterId),
        new("Mode",             item => item.Mode),
        new("Conflict Strategy", item => item.ConflictStrategy),
        new("Topics",           item => string.Join(", ", item.Topics)),
        new("Excluded Topics",  item => string.Join(", ", item.ExcludeTopics)),
        new("Sync Interval Ms", item => item.SyncIntervalMs.ToString("F0", CultureInfo.InvariantCulture)),
        new("Max Batch Size",   item => item.MaxBatchSize),
        new("Status",           item => item.IsRunning ? "Running" : item.IsActive ? "Active" : "Inactive"),
    ];
}

// ── KV / Object store columns ──────────────────────────────────────────────────
public static class KvObjectStoreColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<KvBucketSummaryDto>> KvColumns =
    [
        new("Bucket",    item => item.BucketName),
        new("Keys",      item => item.KeyCount),
        new("Revisions", item => item.TotalRevisions),
        new("Size Bytes", item => item.SizeBytes),
        new("Size",      item => ExportFormatHelpers.Bytes(item.SizeBytes)),
    ];

    public static readonly IReadOnlyList<TableExportColumn<ObjectBucketSummaryDto>> ObjectColumns =
    [
        new("Bucket",     item => item.BucketName),
        new("Objects",    item => item.ObjectCount),
        new("Size Bytes", item => item.TotalSizeBytes),
        new("Size",       item => ExportFormatHelpers.Bytes(item.TotalSizeBytes)),
    ];
}

// ── Storage columns ────────────────────────────────────────────────────────────
public static class StorageColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<BackupInfoDto>> BackupColumns =
    [
        new("Backup ID",  item => item.BackupId),
        new("Timestamp",  item => ExportFormatHelpers.Ts(item.Timestamp)),
        new("Size Bytes", item => item.SizeBytes),
        new("Size",       item => ExportFormatHelpers.Bytes(item.SizeBytes)),
        new("Scope",      item => item.Scope ?? "All"),
        new("Status",     item => item.Status),
    ];

    public static readonly IReadOnlyList<TableExportColumn<StorageProviderDto>> ProviderColumns =
    [
        new("Provider ID",    item => item.ProviderId),
        new("Provider",       item => item.ProviderName),
        new("Type",           item => item.ProviderType),
        new("Status",         item => item.Status),
        new("Active",         item => item.IsActive ? "Yes" : "No"),
        new("Healthy",        item => item.IsHealthy ? "Yes" : "No"),
        new("Configured",     item => item.IsConfigured ? "Yes" : "No"),
        new("Total Size Bytes", item => item.TotalSizeBytes),
        new("Free Size Bytes", item => item.FreeSizeBytes),
        new("Segment Count",  item => item.SegmentCount),
        new("Data Directory", item => item.DataDirectory),
    ];
}

// ── Security columns ───────────────────────────────────────────────────────────
public static class ApiKeyColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<ApiKeyDto>> Columns =
    [
        new("Key ID",       item => item.KeyId),
        new("Description",  item => item.Description),
        new("Status",       item => item.Status),
        new("Scopes",       item => string.Join(", ", item.Scopes)),
        new("Tenant Scope", item => item.TenantScope ?? "All"),
        new("Created At",   item => ExportFormatHelpers.Ts(item.CreatedAt)),
        new("Expires At",   item => ExportFormatHelpers.Ts(item.ExpiresAt)),
    ];
}

public static class UserAssignmentColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<UserAssignmentDto>> Columns =
    [
        new("Principal",     item => item.PrincipalId),
        new("Email",         item => item.Email),
        new("Roles",         item => string.Join(", ", item.Roles)),
        new("Tenant Scopes", item => item.TenantScope.Count == 0 ? "All" : string.Join(", ", item.TenantScope)),
        new("Last Login",    item => ExportFormatHelpers.Ts(item.LastLoginAt)),
    ];
}

// ── Encryption columns ─────────────────────────────────────────────────────────
public static class EncryptionColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<string>> KeyColumns =
    [
        new("Key ID", keyId => keyId),
    ];
}

// ── Continuous query columns ───────────────────────────────────────────────────
public static class ContinuousQueryColumnRegistry
{
    public static readonly IReadOnlyList<TableExportColumn<ContinuousQueryDto>> Columns =
    [
        new("Query ID",     item => item.QueryId),
        new("Name",         item => item.Name),
        new("Kind",         item => item.Kind),
        new("Output Topic", item => item.OutputTopic ?? "—"),
        new("Status",       item => item.Status),
        new("Created",      item => item.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)),
    ];
}
