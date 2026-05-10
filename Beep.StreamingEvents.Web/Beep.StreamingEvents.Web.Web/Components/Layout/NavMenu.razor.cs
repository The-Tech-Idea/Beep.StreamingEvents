using Beep.StreamingEvents.Web.Web.Constants;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.WebUtilities;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Layout;

public partial class NavMenu
{
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    // ── DASHBOARD ────────────────────────────────────────────────────────────

    private IReadOnlyList<NavigationLinkItem> HomeLinks { get; } =
    [
        new("Overview", NavConstants.Dashboard, Icons.Material.Filled.Dashboard, NavLinkMatch.All),
        new("Clusters", NavConstants.Cluster,   Icons.Material.Filled.Dns),
    ];

    // ── SELECTED CLUSTER (context-sensitive) ─────────────────────────────────

    private bool HasClusterContext => !string.IsNullOrWhiteSpace(CurrentClusterId);
    private string ClusterSectionTitle => $"SELECTED CLUSTER · {CurrentClusterId}";
    private string? CurrentClusterId => ResolveCurrentClusterId();

    private IReadOnlyList<NavigationLinkItem> ClusterCrudLinks => string.IsNullOrWhiteSpace(CurrentClusterId)
        ? []
        :
        [
            new("Cluster overview", NavConstants.ClusterDetail(CurrentClusterId), Icons.Material.Filled.Dns,    NavLinkMatch.Prefix),
            new("Nodes",            NavConstants.NodesForCluster(CurrentClusterId),           Icons.Material.Filled.Memory),
            new("Topics",           NavConstants.TopicsWorkspaceForCluster(CurrentClusterId), Icons.Material.Filled.Stream),
        ];

    private IReadOnlyList<NavigationLinkItem> ClusterToolLinks => string.IsNullOrWhiteSpace(CurrentClusterId)
        ? []
        :
        [
            new("Topology",       NavConstants.TopologyForCluster(CurrentClusterId),  Icons.Material.Filled.AccountTree),
            new("Cluster config", NavConstants.ClusterConfigFor(CurrentClusterId),    Icons.Material.Filled.SettingsInputComponent),
            new("Local runtime",  NavConstants.LocalRuntimeFor(CurrentClusterId),     Icons.Material.Filled.Computer),
            new("Services",       NavConstants.AdminServices,                          Icons.Material.Filled.Hub),
        ];

    // ── Group expanded state (fields so SSR and client render the same value) ──

    private bool _monitoringExpanded;
    private bool _reliabilityExpanded;
    private bool _platformExpanded;
    private bool _adminExpanded;
    private bool _toolsExpanded;

    protected override void OnInitialized()
    {
        var uri = Navigation.Uri;
        _monitoringExpanded = uri.Contains("/monitoring");
        _reliabilityExpanded = uri.Contains("/reliability");
        _platformExpanded    = uri.Contains("/platform");
        _adminExpanded       = uri.Contains("/admin");
        _toolsExpanded       = uri.Contains("/tools");
    }

    // ── MONITORING ────────────────────────────────────────────────────────────

    private IReadOnlyList<NavigationLinkItem> MonitoringLinks { get; } =
    [
        new("Overview",      NavConstants.Monitoring,    Icons.Material.Filled.MonitorHeart),
        new("Metrics",       NavConstants.Metrics,       Icons.Material.Filled.BarChart),
        new("Observability", NavConstants.Observability, Icons.Material.Filled.TrackChanges),
        new("Alert rules",   NavConstants.AlertRules,    Icons.Material.Filled.NotificationImportant),
    ];

    // ── RELIABILITY ───────────────────────────────────────────────────────────

    private IReadOnlyList<NavigationLinkItem> ReliabilityLinks { get; } =
    [
        new("Overview",       NavConstants.Reliability, Icons.Material.Filled.HealthAndSafety),
        new("Dead letters",   NavConstants.Dlq,         Icons.Material.Filled.ErrorOutline),
        new("Outbox monitor", NavConstants.Outbox,      Icons.Material.Filled.Outbox),
        new("Saga tracker",   NavConstants.Sagas,       Icons.Material.Filled.AccountTree),
    ];

    // ── PLATFORM ──────────────────────────────────────────────────────────────

    private IReadOnlyList<NavigationLinkItem> PlatformLinks { get; } =
    [
        new("Overview",          NavConstants.Platform,       Icons.Material.Filled.Extension),
        new("Connectors",        NavConstants.Connectors,     Icons.Material.Filled.Cable),
        new("Functions",         NavConstants.Functions,      Icons.Material.Filled.Functions),
        new("Query console",     NavConstants.Query,          Icons.Material.Filled.Terminal),
        new("Geo-replication",   NavConstants.GeoReplication, Icons.Material.Filled.PublicOff),
        new("KV / Object store", NavConstants.KvStore,        Icons.Material.Filled.Storage),
    ];

    // ── ADMINISTRATION ────────────────────────────────────────────────────────

    private IReadOnlyList<NavigationLinkItem> AdministrationLinks { get; } =
    [
        new("Overview",    NavConstants.AdminWorkspace, Icons.Material.Filled.AdminPanelSettings),
        new("Tenants",     NavConstants.Tenants,        Icons.Material.Filled.Groups),
        new("Security",    NavConstants.Security,       Icons.Material.Filled.Security),
        new("Storage",     NavConstants.Storage,        Icons.Material.Filled.FolderOpen),
        new("Rate limits", NavConstants.RateLimits,     Icons.Material.Filled.Speed),
        new("Encryption",  NavConstants.Encryption,     Icons.Material.Filled.Lock),
    ];

    // ── TOOLS ─────────────────────────────────────────────────────────────────

    private IReadOnlyList<NavigationLinkItem> ToolsLinks { get; } =
    [
        new("Overview",        NavConstants.Tools,             Icons.Material.Filled.Build),
        new("Diagnostics",     NavConstants.ToolsDiagnostics,  Icons.Material.Filled.BugReport),
        new("Import / Export", NavConstants.ToolsImportExport, Icons.Material.Filled.ImportExport),
    ];

    // ── Helpers ───────────────────────────────────────────────────────────────

    private string? ResolveCurrentClusterId()
    {
        var absoluteUri = Navigation.ToAbsoluteUri(Navigation.Uri);
        var query = QueryHelpers.ParseQuery(absoluteUri.Query);

        if (query.TryGetValue("cluster", out var clusterValues))
        {
            var queryClusterId = clusterValues.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(queryClusterId))
                return queryClusterId;
        }

        var relativePath = Navigation.ToBaseRelativePath(Navigation.Uri);
        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (segments.Length >= 3 &&
            string.Equals(segments[0], "cluster", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(segments[1], "records", StringComparison.OrdinalIgnoreCase))
        {
            return Uri.UnescapeDataString(segments[2]);
        }

        return null;
    }
}
