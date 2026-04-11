namespace Beep.StreamingEvents.Web.Contracts.Constants;

/// <summary>
/// Route prefix constants shared between ApiService and Web.Web.
/// Single source of truth — both projects reference this assembly.
/// </summary>
public static class ApiRouteConstants
{
    public const string V1        = "api/v1";
    public const string Cluster   = $"{V1}/cluster";
    public const string Nodes     = $"{V1}/nodes";
    public const string Topics    = $"{V1}/topics";
    public const string Consumers = $"{V1}/consumers";
    public const string Messages  = $"{V1}/messages";
    public const string Dlq       = $"{V1}/dlq";
    public const string Sagas     = $"{V1}/sagas";
    public const string Outbox    = $"{V1}/outbox";
    public const string Schemas   = $"{V1}/schemas";
    public const string Tenants   = $"{V1}/tenants";
    public const string Metrics   = $"{V1}/metrics";
    public const string Storage   = $"{V1}/storage";
    public const string NodeConfig = $"{V1}/node-config";
    public const string Alerts    = $"{V1}/alerts";
    public const string Security  = $"{V1}/security";
    public const string Connectors = $"{V1}/connectors";
    public const string Functions  = $"{V1}/functions";
    public const string Subscriptions = $"{V1}/subscriptions";
    public const string GeoReplication = $"{V1}/geo-replication";
    public const string KvStore        = $"{V1}/kv";
    public const string ObjectStore    = $"{V1}/objects";
    public const string RateLimits     = $"{V1}/rate-limits";
    public const string Quotas         = $"{V1}/quotas";
    public const string Scheduling     = $"{V1}/scheduling";
    public const string Query          = $"{V1}/query";
    public const string Mcp            = $"{V1}/mcp";
    public const string Observability  = $"{V1}/observability";
    public const string Health    = $"{V1}/health";
}
