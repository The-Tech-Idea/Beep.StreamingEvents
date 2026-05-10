using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    /// <summary>
    /// Returns the admin capability matrix — marks each feature area as Live, Optional,
    /// Restricted, or Stubbed based on which optional services are wired.
    /// </summary>
    /// <remarks>
    /// <para><b>R3-P3-01 G1 (liveness):</b> This evaluation checks service <em>presence</em> only
    /// (non-null), not reachability. A hung watchdog or unresponsive storage provider will still
    /// report its capability as "Live". Callers requiring liveness guarantees should combine this
    /// matrix with the <see cref="StreamingHealthAggregator"/> results.</para>
    /// <para><b>R3-P3-01 G3 (registration):</b> Every new admin domain partial must add exactly
    /// one entry to this method before shipping (AR1).</para>
    /// </remarks>
    public Task<OperationResult<IReadOnlyList<AdminCapabilityDto>>> GetCapabilitiesAsync(
        CancellationToken ct = default)
    {
        var evaluatedAt = DateTimeOffset.UtcNow;

        IReadOnlyList<AdminCapabilityDto> capabilities =
        [
            CreateCapability(
                key: "cluster-summary",
                displayName: "Cluster Summary",
                availability: "Live",
                isEnabled: true,
                detail: "Cluster and topic summaries are always available, with an in-memory fallback when broker admin data is unavailable.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "node-health",
                displayName: "Node Health",
                availability: _watchdog is not null ? "Live" : "Optional",
                isEnabled: _watchdog is not null,
                detail: _watchdog is not null
                    ? "Watchdog-backed node health snapshots are enabled."
                    : "Watchdog is not configured; node health endpoints return 501.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "topics-retention",
                displayName: "Topics And Retention",
                availability: "Live",
                isEnabled: true,
                detail: "Topic CRUD and retention policy management are storage-backed and always available in the admin surface.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "consumer-groups",
                displayName: "Consumer Groups",
                availability: "Restricted",
                isEnabled: true,
                detail: _consumerService.HasLagCalculator
                    ? "Read and reset flows are available; delete remains unsupported by the broker client. Per-partition lag detail is enabled."
                    : "Read and reset flows are available; delete remains unsupported and per-partition lag detail requires the lag calculator service.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "messages-reliability",
                displayName: "Messages, DLQ, And Outbox",
                availability: "Live",
                isEnabled: true,
                detail: "Message inspection/produce, DLQ replay/purge, and outbox inspection are active.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "schemas",
                displayName: "Schemas",
                availability: "Live",
                isEnabled: true,
                detail: "Schema registration, validation, and deletion are active through the schema registry.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "tenants",
                displayName: "Tenants",
                availability: _tenantService.HasLifecycleService ? "Live" : "Restricted",
                isEnabled: true,
                detail: _tenantService.HasLifecycleService
                    ? "Tenant lifecycle operations are fully enabled through the lifecycle service."
                    : "Core tenant CRUD is available, but suspend/activate/retire operations require TenantLifecycleService.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "current-metrics",
                displayName: "Current Metrics",
                availability: "Live",
                isEnabled: true,
                detail: "Current runtime metrics are projected from the runtime read model and lag monitor.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "metric-history-lineage-alerts",
                displayName: "Metric History, Lineage, And Alerts",
                availability: "Optional",
                isEnabled: _metricHistory is not null || _lineageTracker is not null || _alertManager is not null,
                detail: BuildObservabilityDetail(),
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "storage-management",
                displayName: "Storage Management",
                availability: "Restricted",
                isEnabled: true,
                detail: "Provider list, backup, restore, and migration bookkeeping are available; compaction, segment inspection, segment deletion, and live provider switching remain unsupported.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "tiered-storage",
                displayName: "Tiered Storage",
                availability: _storageService.HasTierMigrationService ? "Live" : "Optional",
                isEnabled: _storageService.HasTierMigrationService,
                detail: _storageService.HasTierMigrationService
                    ? "Tier distribution, overview, status, and manual migration triggers are enabled."
                    : "Tiered storage is not configured.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "retention-metrics",
                displayName: "Retention Metrics",
                availability: _storageService.HasRetentionService ? "Live" : "Optional",
                isEnabled: _storageService.HasRetentionService,
                detail: _storageService.HasRetentionService
                    ? "Retention enforcement metrics are available."
                    : "Retention enforcement service is not configured.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "replication-isr",
                displayName: "Replication ISR",
                availability: _replicationManager is not null ? "Live" : "Optional",
                isEnabled: _replicationManager is not null,
                detail: _replicationManager is not null
                    ? "ISR status and partition-level replica lag are enabled."
                    : "Replication manager is not configured.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "geo-replication",
                displayName: "Geo Replication",
                availability: "Optional",
                isEnabled: _clusterRegistry is not null && _geoReplicationManager is not null && _clusterFailoverManager is not null && _replicationMonitor is not null,
                detail: BuildGeoReplicationDetail(),
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "security-audit",
                displayName: "Security And Audit",
                availability: "Live",
                isEnabled: true,
                detail: "Auth configuration, user roles, API keys, and audit history are enabled through the configured stores.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "encryption",
                displayName: "Encryption",
                availability: _encryptionProvider is not null ? "Restricted" : "Optional",
                isEnabled: _encryptionProvider is not null,
                detail: _encryptionProvider is not null
                    ? "Key listing, generation, and rotation are enabled; key deletion remains a placeholder and topic encryption config is still in-memory."
                    : "Encryption provider is not configured; topic encryption config remains locally editable only.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "connectors",
                displayName: "Connectors",
                availability: _connectorManager is not null ? "Live" : "Optional",
                isEnabled: _connectorManager is not null,
                // R3-P3-03 G2: Include connector health summary in capability detail.
                detail: _connectorManager is not null
                    ? "Connector lifecycle and health endpoints are enabled. Individual connector health is reported per-connector via the connector admin API."
                    : "Connector framework is not configured; connector health is unavailable.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "functions",
                displayName: "Functions",
                availability: _functionManager is not null ? "Live" : "Optional",
                isEnabled: _functionManager is not null,
                detail: _functionManager is not null
                    ? "Function deployment and lifecycle operations are enabled."
                    : "Function manager is not configured.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "subscriptions",
                displayName: "Subscriptions",
                availability: "Restricted",
                isEnabled: true,
                detail: "Subscription listing, detail, delete, and disconnect are available; create can still fail when the requested manager type is not configured.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "rate-limit-quota-scheduling",
                displayName: "Rate Limiting, Quotas, And Scheduling",
                availability: "Optional",
                isEnabled: _rateLimiter is not null || _quotaService is not null || _scheduler is not null,
                detail: BuildRateQuotaSchedulingDetail(),
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "query-engine",
                displayName: "BeepQL Query Engine",
                availability: _queryExecutor is not null ? "Live" : "Optional",
                isEnabled: _queryExecutor is not null,
                detail: _queryExecutor is not null
                    ? "Query execution, explain, and continuous-query admin are enabled."
                    : "Query engine is not configured.",
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "kv-object-store",
                displayName: "KV And Object Store",
                availability: "Optional",
                isEnabled: _kvBroker is not null && _kvSerializer is not null,
                detail: BuildKvObjectStoreDetail(),
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "mcp-and-nl",
                displayName: "MCP And Natural Language Query",
                availability: "Optional",
                isEnabled: false,  // MCP extracted to Beep.StreamingEvents.Mcp (Sprint 07)
                detail: BuildMcpDetail(),
                evaluatedAt: evaluatedAt),
            CreateCapability(
                key: "sagas",
                displayName: "Sagas",
                availability: "Restricted",
                isEnabled: true,
                detail: "Saga inspection is enabled, but manual compensation stays blocked behind domain-owned workflows.",
                evaluatedAt: evaluatedAt),
            // R3-P3-01 G2: Ensure every admin domain partial has a capability entry.
            CreateCapability(
                key: "node-admin",
                displayName: "Node Administration",
                availability: _nodeAdminManager is not null ? "Live" : "Optional",
                isEnabled: _nodeAdminManager is not null,
                detail: _nodeAdminManager is not null
                    ? "Node registration, removal, and rolling restart operations are enabled."
                    : "Node admin manager is not configured; node admin operations return 501.",
                evaluatedAt: evaluatedAt)
        ];

        return Task.FromResult(OperationResult<IReadOnlyList<AdminCapabilityDto>>.Ok(capabilities));
    }

    private static AdminCapabilityDto CreateCapability(
        string key,
        string displayName,
        string availability,
        bool isEnabled,
        string detail,
        DateTimeOffset evaluatedAt)
        => new()
        {
            Key = key,
            DisplayName = displayName,
            Availability = availability,
            IsEnabled = isEnabled,
            Detail = detail,
            EvaluatedAt = evaluatedAt
        };

    private string BuildObservabilityDetail()
    {
        var enabled = new List<string>();
        if (_metricHistory is not null) enabled.Add("metric history");
        if (_lineageTracker is not null) enabled.Add("lineage");
        if (_alertManager is not null) enabled.Add("alerts");
        if (_playground is not null) enabled.Add("playground");
        if (_configValidator is not null) enabled.Add("config validation");
        if (_migrationAssistant is not null) enabled.Add("migration assistant");

        return enabled.Count > 0
            ? $"Enabled: {string.Join(", ", enabled)}."
            : "Observability add-ons are not configured.";
    }

    private string BuildGeoReplicationDetail()
    {
        var enabled = new List<string>();
        if (_clusterRegistry is not null) enabled.Add("cluster registry");
        if (_geoReplicationManager is not null) enabled.Add("policy manager");
        if (_clusterFailoverManager is not null) enabled.Add("failover manager");
        if (_replicationMonitor is not null) enabled.Add("replication monitor");

        return enabled.Count == 4
            ? "Remote clusters, policies, status, and failover controls are enabled."
            : enabled.Count > 0
                ? $"Partially configured: {string.Join(", ", enabled)}."
                : "Geo-replication is not configured.";
    }

    private string BuildRateQuotaSchedulingDetail()
    {
        var enabled = new List<string>();
        if (_rateLimiter is not null) enabled.Add("rate limiting");
        if (_quotaService is not null) enabled.Add("quotas");
        if (_scheduler is not null) enabled.Add("scheduling");

        return enabled.Count > 0
            ? $"Enabled: {string.Join(", ", enabled)}."
            : "Rate limiter, quota service, and scheduler are not configured.";
    }

    private string BuildKvObjectStoreDetail()
    {
        if (_kvBroker is null || _kvSerializer is null)
            return "KV broker and serializer are not configured.";

        return _kvPayloadStore is not null
            ? "KV buckets and object-store buckets are enabled."
            : "KV buckets are enabled; object-store buckets require a payload store.";
    }

    private string BuildMcpDetail()
    {
        // MCP was extracted to Beep.StreamingEvents.Mcp (Sprint 07).
        // Core has no visibility into MCP runtime — callers should use IMcpAdminService.
        return "MCP support is provided by the Beep.StreamingEvents.Mcp package (external).";
    }
}