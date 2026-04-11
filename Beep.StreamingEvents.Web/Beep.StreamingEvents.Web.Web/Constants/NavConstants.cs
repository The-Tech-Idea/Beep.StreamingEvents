namespace Beep.StreamingEvents.Web.Web.Constants;

/// <summary>Client-side navigation URLs for the admin shell.</summary>
public static class NavConstants
{
    public const string Dashboard = "/";
    public const string Topics    = "/topics";
    public const string Consumers = "/consumers";
    public const string Messages  = "/messages";
    public const string Dlq       = "/dlq";
    public const string Sagas     = "/sagas";
    public const string Outbox    = "/outbox";
    public const string Schemas   = "/schemas";
    public const string Tenants   = "/tenants";
    public const string Metrics   = "/metrics";
    public const string Observability = "/observability";
    public const string Storage   = "/storage";
    public const string Security  = "/security";

    // ── Node Administration ─────────────────────────────────────────────────
    public const string Nodes          = "/cluster/nodes";
    public const string LocalRuntime   = "/cluster/local-runtime";

    // ── R3 Platform Domains ────────────────────────────────────────────────
    public const string Connectors     = "/connectors";
    public const string GeoReplication = "/geo-replication";
    public const string KvStore        = "/kv-store";
    public const string RateLimits     = "/rate-limits";
    public const string Query          = "/query";
    public const string Functions      = "/functions";
    public const string Encryption     = "/encryption";
}
