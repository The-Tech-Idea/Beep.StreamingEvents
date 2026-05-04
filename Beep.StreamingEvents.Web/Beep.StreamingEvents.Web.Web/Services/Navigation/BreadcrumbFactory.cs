using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Services.Navigation;

/// <summary>
/// Builds breadcrumb trails for detail and nested pages.
/// Each method returns a new <see cref="List{BreadcrumbItem}"/>.
/// </summary>
public static class BreadcrumbFactory
{
    public static List<BreadcrumbItem> TopicDetail(string topicName) =>
    [
        new("Home",   href: NavConstants.Dashboard),
        new("Topics", href: NavConstants.Topics),
        new(topicName, href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> ConsumerGroupDetail(string groupId) =>
    [
        new("Home",            href: NavConstants.Dashboard),
        new("Consumer Groups", href: NavConstants.Consumers),
        new(groupId, href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> MessageBrowser(string topicName) =>
    [
        new("Home",   href: NavConstants.Dashboard, icon: Icons.Material.Filled.Home),
        new("Topics", href: NavConstants.Topics,    icon: Icons.Material.Filled.List),
        new(topicName, href: NavConstants.TopicDetail(topicName), icon: Icons.Material.Filled.Topic),
        new("Messages", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> NodeDetail(string nodeId) =>
    [
        new("Home",  href: NavConstants.Dashboard, icon: Icons.Material.Filled.Home),
        new("Nodes", href: NavConstants.Nodes,     icon: Icons.Material.Filled.Dns),
        new(nodeId, href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> ClusterConfig() =>
    [
        new("Home",          href: NavConstants.Dashboard,    icon: Icons.Material.Filled.Home),
        new("Cluster",       href: NavConstants.Topology,     icon: Icons.Material.Filled.Hub),
        new("Configuration", href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> SchemaDetail(string subject) =>
    [
        new("Schemas", href: NavConstants.Schemas),
        new(subject, href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> TenantDetail(string tenantId, string? displayName = null) =>
    [
        new("Home",    href: NavConstants.Dashboard, icon: Icons.Material.Filled.Home),
        new("Tenants", href: NavConstants.Tenants,   icon: Icons.Material.Filled.Groups),
        new(displayName ?? tenantId, href: null, disabled: true)
    ];

    public static List<BreadcrumbItem> ConnectorDetail(string connectorName) =>
    [
        new("Home",       href: NavConstants.Dashboard,  icon: Icons.Material.Filled.Home),
        new("Connectors", href: NavConstants.Connectors, icon: Icons.Material.Filled.Cable),
        new(connectorName, href: null, disabled: true)
    ];
}
