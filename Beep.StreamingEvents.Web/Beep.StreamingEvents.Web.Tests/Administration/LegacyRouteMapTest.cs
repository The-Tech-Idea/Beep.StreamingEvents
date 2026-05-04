using Beep.StreamingEvents.Web.Web.Constants;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Administration;

public sealed class LegacyRouteMapTest
{
    [Theory]
    [InlineData("", NavConstants.Dashboard)]
    [InlineData("topics", NavConstants.Topics)]
    [InlineData("topics/orders", "/streams/topics/orders")]
    [InlineData("messages?topic=orders", "/streams/messages?topic=orders")]
    [InlineData("consumers/group-a", "/streams/consumers/group-a")]
    [InlineData("schemas/customer-events", "/streams/schemas/customer-events")]
    [InlineData("dlq", NavConstants.Dlq)]
    [InlineData("sagas", NavConstants.Sagas)]
    [InlineData("outbox", NavConstants.Outbox)]
    [InlineData("metrics", NavConstants.Metrics)]
    [InlineData("observability", NavConstants.Observability)]
    [InlineData("observability/alerts", NavConstants.AlertRules)]
    [InlineData("tenants/tenant-1", "/admin/tenants/tenant-1")]
    [InlineData("rate-limits", NavConstants.RateLimits)]
    [InlineData("storage/backup", NavConstants.StorageBackup)]
    [InlineData("security/audit?node=node-1", "/admin/security/audit?node=node-1")]
    [InlineData("connectors/source-a", "/platform/connectors/source-a")]
    [InlineData("geo-replication", NavConstants.GeoReplication)]
    [InlineData("kv-store", NavConstants.KvStore)]
    [InlineData("query", NavConstants.Query)]
    [InlineData("functions/transform-orders", "/platform/functions/transform-orders")]
    [InlineData("encryption", NavConstants.Encryption)]
    [InlineData("cluster/topology", NavConstants.Topology)]
    [InlineData("cluster/config", NavConstants.ClusterConfig)]
    [InlineData("cluster/nodes/node-2", "/admin/cluster/nodes/node-2")]
    [InlineData("cluster/local-runtime#editor", "/admin/cluster/local-runtime#editor")]
    public void TryMap_MapsLegacyRoutesToCanonicalTargets(string legacyRelativePath, string expectedCanonicalPath)
    {
        var actual = LegacyRouteMap.TryMap(legacyRelativePath);

        Assert.Equal(expectedCanonicalPath, actual);
    }

    [Fact]
    public void TryMap_ReturnsNull_WhenRouteIsNotLegacy()
    {
        var actual = LegacyRouteMap.TryMap("admin/login");

        Assert.Null(actual);
    }
}