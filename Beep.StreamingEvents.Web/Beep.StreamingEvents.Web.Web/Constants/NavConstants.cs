namespace Beep.StreamingEvents.Web.Web.Constants;

/// <summary>Client-side navigation URLs for the admin shell.</summary>
public static class NavConstants
{
    public const string Dashboard = "/dashboard";
    public const string Topology  = "/dashboard/topology";
    public const string Cluster   = "/cluster";
    public const string ClusterRecords = "/cluster/records";

    public const string TopicsWorkspace = "/topics";
    public const string TopicRecords = "/topics/records";
    public const string TopicInventory = "/topics/inventory";
    public const string Topics    = TopicInventory;
    public const string Messages  = "/topics/messages";
    public const string Consumers = "/topics/consumers";
    public const string Schemas   = "/topics/schemas";

    public const string Reliability = "/reliability";
    public const string Dlq       = "/reliability/dlq";
    public const string Sagas     = "/reliability/sagas";
    public const string Outbox    = "/reliability/outbox";

    public const string Monitoring    = "/monitoring";
    public const string Metrics       = "/monitoring/metrics";
    public const string Observability = "/monitoring/observability";
    public const string AlertRules    = "/monitoring/observability/alerts";

    public const string Platform       = "/platform";
    public const string Connectors     = "/platform/connectors";
    public const string Functions      = "/platform/functions";
    public const string Query          = "/platform/query";
    public const string GeoReplication = "/platform/geo-replication";
    public const string KvStore        = "/platform/kv-store";

    public const string AdminWorkspace    = "/admin";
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
    public const string Tools             = "/tools";
    public const string ToolsMigration    = "/tools/migration";
    public const string ToolsDiagnostics  = "/tools/diagnostics";
    public const string ToolsImportExport = "/tools/import-export";

    public static string ClusterDetail(string clusterId) => AppendSegment(ClusterRecords, clusterId);
    public static string TopicServices(string topicName, string? clusterId = null)
        => AppendOptionalQuery(AppendSegment(TopicRecords, topicName), "cluster", clusterId);
    public static string TopologyForCluster(string? clusterId)
        => AppendOptionalQuery(Topology, "cluster", clusterId);
    public static string NodesForCluster(string? clusterId)
        => AppendOptionalQuery(Nodes, "cluster", clusterId);
    public static string ClusterConfigFor(string? clusterId)
        => AppendOptionalQuery(ClusterConfig, "cluster", clusterId);
    public static string LocalRuntimeFor(string? clusterId)
        => AppendOptionalQuery(LocalRuntime, "cluster", clusterId);
    public static string ServicesForCluster(string? clusterId)
        => AppendOptionalQuery(AdminServices, "cluster", clusterId);
    public static string TopicsWorkspaceForCluster(string? clusterId)
        => AppendOptionalQuery(TopicsWorkspace, "cluster", clusterId);
    public static string ReliabilityForCluster(string? clusterId)
        => AppendOptionalQuery(Reliability, "cluster", clusterId);
    public static string MonitoringForCluster(string? clusterId)
        => AppendOptionalQuery(Monitoring, "cluster", clusterId);
    public static string PlatformForCluster(string? clusterId)
        => AppendOptionalQuery(Platform, "cluster", clusterId);
    public static string AdminWorkspaceForCluster(string? clusterId)
        => AppendOptionalQuery(AdminWorkspace, "cluster", clusterId);
    public static string ToolsForCluster(string? clusterId)
        => AppendOptionalQuery(Tools, "cluster", clusterId);
    public static string TopicInventoryForCluster(string? clusterId)
        => AppendOptionalQuery(TopicInventory, "cluster", clusterId);
    public static string TopicsForCluster(string? clusterId)
        => TopicInventoryForCluster(clusterId);
    public static string MessagesForCluster(string? clusterId)
        => AppendOptionalQuery(Messages, "cluster", clusterId);
    public static string ConsumersForCluster(string? clusterId)
        => AppendOptionalQuery(Consumers, "cluster", clusterId);
    public static string SchemasForCluster(string? clusterId)
        => AppendOptionalQuery(Schemas, "cluster", clusterId);
    public static string TopicDetail(string topicName, string? clusterId = null)
        => AppendOptionalQuery(AppendSegment(Topics, topicName), "cluster", clusterId);
    public static string ConsumerDetail(string groupId, string? topicName = null, string? clusterId = null)
    {
        var route = AppendSegment(Consumers, groupId);
        route = AppendOptionalQuery(route, "topic", topicName);
        return AppendOptionalQuery(route, "cluster", clusterId);
    }

    public static string MessagesForTopic(string topicName, string? clusterId = null)
    {
        var route = AppendQuery(Messages, "topic", topicName);
        return AppendOptionalQuery(route, "cluster", clusterId);
    }

    public static string TopicMessages(string topicName, string? clusterId = null)
        => AppendOptionalQuery(AppendSegment(Messages, topicName), "cluster", clusterId);
    public static string TopicConsumers(string topicName, string? clusterId = null)
    {
        var route = AppendQuery(Consumers, "topic", topicName);
        return AppendOptionalQuery(route, "cluster", clusterId);
    }

    public static string TopicSchemas(string topicName, string? clusterId = null)
    {
        var route = AppendQuery(Schemas, "topic", topicName);
        return AppendOptionalQuery(route, "cluster", clusterId);
    }

    public static string SchemaDetail(string subject, string? topicName = null, string? clusterId = null)
    {
        var route = AppendSegment(Schemas, subject);
        route = AppendOptionalQuery(route, "topic", topicName);
        return AppendOptionalQuery(route, "cluster", clusterId);
    }
    public static string TenantDetail(string tenantId) => AppendSegment(Tenants, tenantId);
    public static string ConnectorDetail(string name) => AppendSegment(Connectors, name);
    public static string FunctionDetail(string name) => AppendSegment(Functions, name);
    public static string NodeDetail(string nodeId, string? clusterId = null)
        => AppendOptionalQuery(AppendSegment(Nodes, nodeId), "cluster", clusterId);

    // ── Beginner Mode Routes ────────────────────────────────────────
    public const string BeginnerHome = "/beginner";
    public const string BeginnerClusters = "/beginner/clusters";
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

    public static string BeginnerCluster(string clusterId) => AppendSegment(BeginnerClusters, clusterId);
    public static string BeginnerClusterGettingStarted(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "getting-started");
    public static string BeginnerClusterCreateTopic(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "create-topic");
    public static string BeginnerClusterMyTopics(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "my-topics");
    public static string BeginnerClusterSendMessage(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "send-message");
    public static string BeginnerClusterCreateConsumer(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "create-consumer");
    public static string BeginnerClusterMyConsumers(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "my-consumers");
    public static string BeginnerClusterReliability(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "reliability");
    public static string BeginnerClusterDlq(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "dlq");
    public static string BeginnerClusterDlqRetry(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "dlq/retry");
    public static string BeginnerClusterSagas(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "sagas");
    public static string BeginnerClusterOutbox(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "outbox");
    public static string BeginnerClusterSchemas(string clusterId) => AppendSegment(BeginnerCluster(clusterId), "schemas");

    private static string AppendSegment(string route, string value)
        => $"{route}/{Uri.EscapeDataString(value)}";

    private static string AppendQuery(string route, string name, string value)
        => route.Contains('?', StringComparison.Ordinal)
            ? $"{route}&{name}={Uri.EscapeDataString(value)}"
            : $"{route}?{name}={Uri.EscapeDataString(value)}";

    private static string AppendOptionalQuery(string route, string name, string? value)
        => string.IsNullOrWhiteSpace(value)
            ? route
            : AppendQuery(route, name, value);
}
