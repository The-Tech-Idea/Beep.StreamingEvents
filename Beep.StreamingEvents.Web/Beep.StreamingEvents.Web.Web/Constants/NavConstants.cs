namespace Beep.StreamingEvents.Web.Web.Constants;

/// <summary>Client-side navigation URLs for the admin shell.</summary>
public static class NavConstants
{
    public const string Dashboard = "/dashboard";
    public const string Topology  = "/dashboard/topology";

    public const string Topics    = "/streams/topics";
    public const string Messages  = "/streams/messages";
    public const string Consumers = "/streams/consumers";
    public const string Schemas   = "/streams/schemas";

    public const string Dlq       = "/reliability/dlq";
    public const string Sagas     = "/reliability/sagas";
    public const string Outbox    = "/reliability/outbox";

    public const string Metrics       = "/monitoring/metrics";
    public const string Observability = "/monitoring/observability";
    public const string AlertRules    = "/monitoring/observability/alerts";

    public const string Connectors     = "/platform/connectors";
    public const string Functions      = "/platform/functions";
    public const string Query          = "/platform/query";
    public const string GeoReplication = "/platform/geo-replication";
    public const string KvStore        = "/platform/kv-store";

    public const string Tenants           = "/admin/tenants";
    public const string RateLimits        = "/admin/rate-limits";
    public const string Storage           = "/admin/storage";
    public const string StorageBackup     = "/admin/storage/backup";
    public const string StoragePartitions = "/admin/storage/partitions";
    public const string Security          = "/admin/security";
    public const string SecurityUsers     = "/admin/security/users";
    public const string SecurityApiKeys   = "/admin/security/api-keys";
    public const string SecurityAudit     = "/admin/security/audit";
    public const string SecurityAuth      = "/admin/security/auth";
    public const string Encryption        = "/admin/encryption";
    public const string ClusterConfig     = "/admin/cluster/config";
    public const string Nodes             = "/admin/cluster/nodes";
    public const string LocalRuntime      = "/admin/cluster/local-runtime";
    public const string AdminServices     = "/admin/services";

    // ── Tools ─────────────────────────────────────────────────────────
    public const string ToolsMigration    = "/tools/migration";
    public const string ToolsDiagnostics  = "/tools/diagnostics";
    public const string ToolsImportExport = "/tools/import-export";

    public static string TopicDetail(string topicName) => AppendSegment(Topics, topicName);
    public static string ConsumerDetail(string groupId) => AppendSegment(Consumers, groupId);
    public static string MessagesForTopic(string topicName) => $"{Messages}?topic={Uri.EscapeDataString(topicName)}";
    public static string TopicMessages(string topicName) => AppendSegment(Messages, topicName);
    public static string SchemaDetail(string subject) => AppendSegment(Schemas, subject);
    public static string TenantDetail(string tenantId) => AppendSegment(Tenants, tenantId);
    public static string ConnectorDetail(string name) => AppendSegment(Connectors, name);
    public static string FunctionDetail(string name) => AppendSegment(Functions, name);
    public static string NodeDetail(string nodeId) => AppendSegment(Nodes, nodeId);

    // ── Beginner Mode Routes ────────────────────────────────────────
    public const string BeginnerHome = "/beginner";
    public const string BeginnerGettingStarted = "/beginner/getting-started";
    public const string BeginnerCreateTopic = "/beginner/create-topic";
    public const string BeginnerMyTopics = "/beginner/my-topics";
    public const string BeginnerSendMessage = "/beginner/send-message";
    public const string BeginnerCreateConsumer = "/beginner/create-consumer";
    public const string BeginnerMyConsumers = "/beginner/my-consumers";
    public const string BeginnerDlq = "/beginner/dlq";
    public const string BeginnerDlqRetry = "/beginner/dlq/retry";
    public const string BeginnerSagas = "/beginner/sagas";
    public const string BeginnerOutbox = "/beginner/outbox";
    public const string BeginnerSchemas = "/beginner/schemas";
    public const string BeginnerReliability = "/beginner/reliability";
    public const string BeginnerPlatform = "/beginner/platform";
    public const string BeginnerCreateConnector = "/beginner/connectors/create";
    public const string BeginnerDeployFunction = "/beginner/functions/deploy";
    public const string BeginnerBeepQL = "/beginner/query";
    public const string BeginnerSettings = "/beginner/settings";

    private static string AppendSegment(string route, string value)
        => $"{route}/{Uri.EscapeDataString(value)}";
}
