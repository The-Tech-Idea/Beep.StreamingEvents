using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Services.Navigation;

/// <summary>
/// Builds breadcrumb trails for detail and nested pages.
/// Each method returns a new <see cref="List{BreadcrumbItem}"/>.
/// </summary>
public static class BreadcrumbFactory
{
    private const string RemoteClusterPrefix = "remote::";

    public static List<BreadcrumbItem> Cluster() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Clusters", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> ClusterDetail(string clusterId, string? displayName = null) =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Clusters", href: NavConstants.Cluster, icon: Icons.Material.Filled.Dns),
        new(displayName ?? clusterId, href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> ClusterTopology(string? clusterId = null)
        =>
        [
            new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
            ..ClusterTrail(clusterId),
            new("Cluster Topology", href: null, disabled: true)
        ];

    public static List<BreadcrumbItem> ClusterNodes(string? clusterId = null)
        =>
        [
            new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
            ..ClusterTrail(clusterId),
            new("Nodes", href: null, disabled: true)
        ];

    public static List<BreadcrumbItem> LocalRuntime(string? clusterId = null)
        =>
        [
            new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
            ..ClusterTrail(clusterId),
            new("Local Runtime", href: null, disabled: true)
        ];

    public static List<BreadcrumbItem> ClusterServices(string? clusterId = null)
        =>
        [
            new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
            ..ClusterTrail(clusterId),
            new("Services", href: null, disabled: true)
        ];

    public static List<BreadcrumbItem> TopicsWorkspace(string? clusterId = null)
        => string.IsNullOrWhiteSpace(clusterId)
            ?
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                new("Topics", href: null, disabled: true)
            ]
            :
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                ..ClusterTrail(clusterId),
                new("Topics", href: null, disabled: true)
            ];

    public static List<BreadcrumbItem> SelectedTopic(string topicName, string? clusterId = null)
        => string.IsNullOrWhiteSpace(clusterId)
            ?
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                new(topicName, href: null, disabled: true)
            ]
            :
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                ..ClusterTrail(clusterId),
                new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                new(topicName, href: null, disabled: true)
            ];

    public static List<BreadcrumbItem> Monitoring() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Monitoring & Alerts", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Metrics() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Monitoring & Alerts", href: NavConstants.Monitoring, icon: Icons.Material.Filled.MonitorHeart),
        new("Metrics", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Observability() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Monitoring & Alerts", href: NavConstants.Monitoring, icon: Icons.Material.Filled.MonitorHeart),
        new("Observability", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> AlertRules() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Monitoring & Alerts", href: NavConstants.Monitoring, icon: Icons.Material.Filled.MonitorHeart),
        new("Alert Rules", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Security() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Governance / Admin Workspace", href: NavConstants.AdminWorkspace, icon: Icons.Material.Filled.AdminPanelSettings),
        new("Security & ACL", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> SecurityUsers() =>
    [
        ..Security(),
        new("Users & Roles", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> SecurityApiKeys() =>
    [
        ..Security(),
        new("API Keys", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> SecurityAudit() =>
    [
        ..Security(),
        new("Audit Log", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> SecurityAuth() =>
    [
        ..Security(),
        new("Auth Configuration", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> AdminWorkspace() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Governance / Admin Workspace", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Storage() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Governance / Admin Workspace", href: NavConstants.AdminWorkspace, icon: Icons.Material.Filled.AdminPanelSettings),
        new("Storage", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> StorageBackup() =>
    [
        ..Storage(),
        new("Backup / Restore", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> StoragePartitions() =>
    [
        ..Storage(),
        new("Partition Storage", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> RateLimits() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Governance / Admin Workspace", href: NavConstants.AdminWorkspace, icon: Icons.Material.Filled.AdminPanelSettings),
        new("Rate Limits & Quotas", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Tenants() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Governance / Admin Workspace", href: NavConstants.AdminWorkspace, icon: Icons.Material.Filled.AdminPanelSettings),
        new("Tenants", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Encryption() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Governance / Admin Workspace", href: NavConstants.AdminWorkspace, icon: Icons.Material.Filled.AdminPanelSettings),
        new("Encryption Keys", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Topics(string? clusterId = null)
        => string.IsNullOrWhiteSpace(clusterId)
            ?
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                new("Inventory", href: null, disabled: true)
            ]
            :
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                ..ClusterTrail(clusterId),
                new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                new("Inventory", href: null, disabled: true)
            ];

    public static List<BreadcrumbItem> Messages(string? clusterId = null)
        => string.IsNullOrWhiteSpace(clusterId)
            ?
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                new("Messages", href: null, disabled: true)
            ]
            :
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                ..ClusterTrail(clusterId),
                new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                new("Messages", href: null, disabled: true)
            ];

    public static List<BreadcrumbItem> ConsumerGroups(string? topicName = null, string? clusterId = null)
        => string.IsNullOrWhiteSpace(topicName)
            ? string.IsNullOrWhiteSpace(clusterId)
                ?
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                    new("Consumer Groups", href: null, disabled: true)
                ]
                :
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    ..ClusterTrail(clusterId),
                    new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                    new("Consumer Groups", href: null, disabled: true)
                ]
            : string.IsNullOrWhiteSpace(clusterId)
                ?
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                    new(topicName, href: NavConstants.TopicServices(topicName), icon: Icons.Material.Filled.Stream),
                    new("Consumer Groups", href: null, disabled: true)
                ]
                :
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    ..ClusterTrail(clusterId),
                    new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                    new(topicName, href: NavConstants.TopicServices(topicName, clusterId), icon: Icons.Material.Filled.Stream),
                    new("Consumer Groups", href: null, disabled: true)
                ];

    public static List<BreadcrumbItem> Schemas(string? topicName = null, string? clusterId = null)
        => string.IsNullOrWhiteSpace(topicName)
            ? string.IsNullOrWhiteSpace(clusterId)
                ?
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                    new("Schema Registry", href: null, disabled: true)
                ]
                :
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    ..ClusterTrail(clusterId),
                    new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                    new("Schema Registry", href: null, disabled: true)
                ]
            : string.IsNullOrWhiteSpace(clusterId)
                ?
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                    new(topicName, href: NavConstants.TopicServices(topicName), icon: Icons.Material.Filled.Stream),
                    new("Schema Registry", href: null, disabled: true)
                ]
                :
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    ..ClusterTrail(clusterId),
                    new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                    new(topicName, href: NavConstants.TopicServices(topicName, clusterId), icon: Icons.Material.Filled.Stream),
                    new("Schema Registry", href: null, disabled: true)
                ];

    public static List<BreadcrumbItem> Connectors() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Platform & Extensions", href: NavConstants.Platform, icon: Icons.Material.Filled.Extension),
        new("Connectors", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Platform() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Platform & Extensions", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Functions() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Platform & Extensions", href: NavConstants.Platform, icon: Icons.Material.Filled.Extension),
        new("Functions", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> BeepQL() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Platform & Extensions", href: NavConstants.Platform, icon: Icons.Material.Filled.Extension),
        new("BeepQL Console", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> GeoReplication() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Platform & Extensions", href: NavConstants.Platform, icon: Icons.Material.Filled.Extension),
        new("Geo-Replication", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> KvStore() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Platform & Extensions", href: NavConstants.Platform, icon: Icons.Material.Filled.Extension),
        new("KV / Object Store", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Tools() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Tools & Migration", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> ToolsMigration() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Tools & Migration", href: NavConstants.Tools, icon: Icons.Material.Filled.Build),
        new("Kafka Migration", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> ToolsDiagnostics() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Tools & Migration", href: NavConstants.Tools, icon: Icons.Material.Filled.Build),
        new("Diagnostics", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> ToolsImportExport() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Tools & Migration", href: NavConstants.Tools, icon: Icons.Material.Filled.Build),
        new("Import / Export", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Reliability() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Reliability", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Dlq() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Reliability", href: NavConstants.Reliability, icon: Icons.Material.Filled.HealthAndSafety),
        new("Dead Letter Queue", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Sagas() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Reliability", href: NavConstants.Reliability, icon: Icons.Material.Filled.HealthAndSafety),
        new("Sagas", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> Outbox() =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Reliability", href: NavConstants.Reliability, icon: Icons.Material.Filled.HealthAndSafety),
        new("Outbox", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> TopicDetail(string topicName, string? clusterId = null)
        => string.IsNullOrWhiteSpace(clusterId)
            ?
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                new(topicName, href: NavConstants.TopicServices(topicName), icon: Icons.Material.Filled.Stream),
                new("Topic Detail", href: null, disabled: true)
            ]
            :
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                ..ClusterTrail(clusterId),
                new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                new(topicName, href: NavConstants.TopicServices(topicName, clusterId), icon: Icons.Material.Filled.Stream),
                new("Topic Detail", href: null, disabled: true)
            ];

    public static List<BreadcrumbItem> ConsumerGroupDetail(string groupId, string? topicName = null, string? clusterId = null)
        => string.IsNullOrWhiteSpace(topicName)
            ? string.IsNullOrWhiteSpace(clusterId)
                ?
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                    new("Consumer Groups", href: NavConstants.Consumers, icon: Icons.Material.Filled.Groups),
                    new(groupId, href: null, disabled: true)
                ]
                :
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    ..ClusterTrail(clusterId),
                    new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                    new("Consumer Groups", href: NavConstants.ConsumersForCluster(clusterId), icon: Icons.Material.Filled.Groups),
                    new(groupId, href: null, disabled: true)
                ]
            : string.IsNullOrWhiteSpace(clusterId)
                ?
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                    new(topicName, href: NavConstants.TopicServices(topicName), icon: Icons.Material.Filled.Stream),
                    new("Consumer Groups", href: NavConstants.TopicConsumers(topicName), icon: Icons.Material.Filled.Groups),
                    new(groupId, href: null, disabled: true)
                ]
                :
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    ..ClusterTrail(clusterId),
                    new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                    new(topicName, href: NavConstants.TopicServices(topicName, clusterId), icon: Icons.Material.Filled.Stream),
                    new("Consumer Groups", href: NavConstants.TopicConsumers(topicName, clusterId), icon: Icons.Material.Filled.Groups),
                    new(groupId, href: null, disabled: true)
                ];

    public static List<BreadcrumbItem> MessageBrowser(string topicName, string? clusterId = null)
        => string.IsNullOrWhiteSpace(clusterId)
            ?
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                new(topicName, href: NavConstants.TopicServices(topicName), icon: Icons.Material.Filled.Stream),
                new("Messages", href: null, disabled: true)
            ]
            :
            [
                new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                ..ClusterTrail(clusterId),
                new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                new(topicName, href: NavConstants.TopicServices(topicName, clusterId), icon: Icons.Material.Filled.Stream),
                new("Messages", href: null, disabled: true)
            ];

    public static List<BreadcrumbItem> NodeDetail(string nodeId, string? clusterId = null)
        =>
        [
            new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
            ..ClusterTrail(clusterId),
            new("Nodes", href: NavConstants.NodesForCluster(clusterId), icon: Icons.Material.Filled.Memory),
            new(nodeId, href: null, disabled: true)
        ];

    public static List<BreadcrumbItem> ClusterConfig(string? clusterId = null)
        =>
        [
            new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
            ..ClusterTrail(clusterId),
            new("Cluster Config", href: null, disabled: true)
        ];

    public static List<BreadcrumbItem> SchemaDetail(string subject, string? topicName = null, string? clusterId = null)
        => string.IsNullOrWhiteSpace(topicName)
            ? string.IsNullOrWhiteSpace(clusterId)
                ?
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                    new("Schemas", href: NavConstants.Schemas, icon: Icons.Material.Filled.Schema),
                    new(subject, href: null, disabled: true)
                ]
                :
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    ..ClusterTrail(clusterId),
                    new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                    new("Schemas", href: NavConstants.SchemasForCluster(clusterId), icon: Icons.Material.Filled.Schema),
                    new(subject, href: null, disabled: true)
                ]
            : string.IsNullOrWhiteSpace(clusterId)
                ?
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    new("Topics", href: NavConstants.TopicsWorkspace, icon: Icons.Material.Filled.Stream),
                    new(topicName, href: NavConstants.TopicServices(topicName), icon: Icons.Material.Filled.Stream),
                    new("Schemas", href: NavConstants.TopicSchemas(topicName), icon: Icons.Material.Filled.Schema),
                    new(subject, href: null, disabled: true)
                ]
                :
                [
                    new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
                    ..ClusterTrail(clusterId),
                    new("Topics", href: NavConstants.TopicsWorkspaceForCluster(clusterId), icon: Icons.Material.Filled.Stream),
                    new(topicName, href: NavConstants.TopicServices(topicName, clusterId), icon: Icons.Material.Filled.Stream),
                    new("Schemas", href: NavConstants.TopicSchemas(topicName, clusterId), icon: Icons.Material.Filled.Schema),
                    new(subject, href: null, disabled: true)
                ];

    public static List<BreadcrumbItem> TenantDetail(string tenantId, string? displayName = null) =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Governance / Admin Workspace", href: NavConstants.AdminWorkspace, icon: Icons.Material.Filled.AdminPanelSettings),
        new("Tenants", href: NavConstants.Tenants, icon: Icons.Material.Filled.Groups),
        new(displayName ?? tenantId, href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> ConnectorDetail(string connectorName) =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Platform & Extensions", href: NavConstants.Platform, icon: Icons.Material.Filled.Extension),
        new("Connectors", href: NavConstants.Connectors, icon: Icons.Material.Filled.Cable),
        new(connectorName, href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> FunctionDetail(string functionName) =>
    [
        new("Dashboard", href: NavConstants.Dashboard, icon: Icons.Material.Filled.Dashboard),
        new("Platform & Extensions", href: NavConstants.Platform, icon: Icons.Material.Filled.Extension),
        new("Functions", href: NavConstants.Functions, icon: Icons.Material.Filled.Functions),
        new(functionName, href: null, disabled: true)
    ];

    private static IEnumerable<BreadcrumbItem> ClusterTrail(string? clusterId)
        => string.IsNullOrWhiteSpace(clusterId)
            ? [new("Clusters", href: NavConstants.Cluster, icon: Icons.Material.Filled.Dns)]
            :
            [
                new("Clusters", href: NavConstants.Cluster, icon: Icons.Material.Filled.Dns),
                new(FormatClusterDisplayName(clusterId), href: NavConstants.ClusterDetail(clusterId), icon: Icons.Material.Filled.Dns)
            ];

    private static string FormatClusterDisplayName(string clusterId)
    {
        if (string.Equals(clusterId, "current", StringComparison.OrdinalIgnoreCase))
        {
            return "Current cluster";
        }

        return clusterId.StartsWith(RemoteClusterPrefix, StringComparison.OrdinalIgnoreCase)
            ? clusterId[RemoteClusterPrefix.Length..]
            : clusterId;
    }
}
