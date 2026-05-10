namespace Beep.StreamingEvents.Web.Web.Constants;

/// <summary>Maps legacy admin-shell routes onto the Phase 5 canonical navigation structure.</summary>
public static class LegacyRouteMap
{
    private static readonly (string LegacyPrefix, string CanonicalPrefix)[] PrefixMappings =
    [
        ("streams/records", NavConstants.TopicRecords),
        ("streams/topics", NavConstants.TopicInventory),
        ("streams/messages", NavConstants.Messages),
        ("streams/consumers", NavConstants.Consumers),
        ("streams/schemas", NavConstants.Schemas),
        ("streams", NavConstants.TopicsWorkspace),
        ("cluster/local-runtime", NavConstants.LocalRuntime),
        ("cluster/nodes", NavConstants.Nodes),
        ("cluster/config", NavConstants.ClusterConfig),
        ("cluster/topology", NavConstants.Topology),
        ("topics", NavConstants.TopicInventory),
        ("messages", NavConstants.Messages),
        ("consumers", NavConstants.Consumers),
        ("schemas", NavConstants.Schemas),
        ("dlq", NavConstants.Dlq),
        ("sagas", NavConstants.Sagas),
        ("outbox", NavConstants.Outbox),
        ("metrics", NavConstants.Metrics),
        ("observability", NavConstants.Observability),
        ("tenants", NavConstants.Tenants),
        ("rate-limits", NavConstants.RateLimits),
        ("storage", NavConstants.Storage),
        ("security", NavConstants.Security),
        ("connectors", NavConstants.Connectors),
        ("geo-replication", NavConstants.GeoReplication),
        ("kv-store", NavConstants.KvStore),
        ("query", NavConstants.Query),
        ("functions", NavConstants.Functions),
        ("encryption", NavConstants.Encryption),
    ];

    public static string? TryMap(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return NavConstants.Dashboard;

        var fragmentIndex = relativePath.IndexOf('#');
        var fragment = fragmentIndex >= 0 ? relativePath[fragmentIndex..] : string.Empty;
        var pathAndQuery = fragmentIndex >= 0 ? relativePath[..fragmentIndex] : relativePath;
        var queryIndex = pathAndQuery.IndexOf('?');
        var query = queryIndex >= 0 ? pathAndQuery[queryIndex..] : string.Empty;
        var path = (queryIndex >= 0 ? pathAndQuery[..queryIndex] : pathAndQuery).Trim('/');

        if (path.Length == 0)
            return $"{NavConstants.Dashboard}{query}{fragment}";

        foreach (var mapping in PrefixMappings)
        {
            if (string.Equals(path, mapping.LegacyPrefix, StringComparison.OrdinalIgnoreCase))
                return $"{mapping.CanonicalPrefix}{query}{fragment}";

            if (path.StartsWith(mapping.LegacyPrefix + "/", StringComparison.OrdinalIgnoreCase))
            {
                var suffix = path[mapping.LegacyPrefix.Length..];
                return $"{mapping.CanonicalPrefix}{suffix}{query}{fragment}";
            }
        }

        return null;
    }
}