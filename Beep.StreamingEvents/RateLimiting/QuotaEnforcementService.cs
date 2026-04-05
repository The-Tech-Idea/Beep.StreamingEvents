using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.RateLimiting;

/// <summary>
/// Tracks per-tenant resource usage and enforces quotas.
/// Soft limits log warnings; hard limits throw <see cref="QuotaExceededException"/>.
/// </summary>
/// <remarks>
/// <para><b>R3-P5-04 G-5 — enforcement gap:</b> Quota CRUD operations exist but no
/// interceptor or pipeline step currently calls <c>CheckPublish</c> or
/// <c>CheckTopicCreation</c> at runtime. <c>Hard</c>/<c>Soft</c>/<c>Report</c>
/// enforcement modes have <em>no runtime binding</em>. Integration with a
/// <c>QuotaEnforcementInterceptor</c> is tracked as a future work item.</para>
/// </remarks>
public sealed class QuotaEnforcementService
{
    private readonly ConcurrentDictionary<string, TenantQuota> _quotas = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, TenantUsageTracker> _trackers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Event raised when a soft limit is breached — callers can wire alerts.</summary>
    public event Action<string, string, string> OnSoftLimitBreached; // tenantId, resource, message

    // ── Quota CRUD ────────────────────────────────────────────────────────

    public void SetQuota(TenantQuota quota)
    {
        if (quota is null) throw new ArgumentNullException(nameof(quota));
        if (string.IsNullOrWhiteSpace(quota.TenantId)) throw new ArgumentException("TenantId required");
        _quotas[quota.TenantId] = quota;
    }

    public TenantQuota GetQuota(string tenantId) =>
        _quotas.TryGetValue(tenantId, out var q) ? q : null;

    public bool RemoveQuota(string tenantId) => _quotas.TryRemove(tenantId, out _);

    public IReadOnlyList<TenantQuota> ListQuotas() => _quotas.Values.ToList();

    // ── Usage Tracking ────────────────────────────────────────────────────

    public void ReportTopicCount(string tenantId, int count) =>
        GetTracker(tenantId).TopicCount = count;

    public void ReportStorageBytes(string tenantId, long bytes) =>
        GetTracker(tenantId).StorageBytes = bytes;

    public void ReportConsumerGroupCount(string tenantId, int count) =>
        GetTracker(tenantId).ConsumerGroupCount = count;

    public void RecordMessagePublished(string tenantId)
    {
        var tracker = GetTracker(tenantId);
        Interlocked.Increment(ref tracker.MessageCount);
        tracker.LastMessageTicks = Environment.TickCount64;
    }

    public TenantUsage GetUsage(string tenantId)
    {
        var tracker = GetTracker(tenantId);
        var quota   = GetQuota(tenantId);

        var usage = new TenantUsage
        {
            TenantId                = tenantId,
            TopicCount              = tracker.TopicCount,
            StorageBytes            = tracker.StorageBytes,
            ConsumerGroupCount      = tracker.ConsumerGroupCount,
            CurrentMessagesPerSecond = tracker.EstimateMessagesPerSecond()
        };

        if (quota is not null)
        {
            if (quota.MaxTopics.HasValue)
                usage.UsagePercentages["topics"] = (double)usage.TopicCount / quota.MaxTopics.Value * 100;
            if (quota.MaxStorageBytes.HasValue)
                usage.UsagePercentages["storage"] = (double)usage.StorageBytes / quota.MaxStorageBytes.Value * 100;
            if (quota.MaxMessagesPerSecond.HasValue)
                usage.UsagePercentages["mps"] = usage.CurrentMessagesPerSecond / quota.MaxMessagesPerSecond.Value * 100;
            if (quota.MaxConsumerGroups.HasValue)
                usage.UsagePercentages["consumerGroups"] = (double)usage.ConsumerGroupCount / quota.MaxConsumerGroups.Value * 100;
        }

        return usage;
    }

    // ── Quota Checks ──────────────────────────────────────────────────────

    public QuotaCheckResult CheckTopicCreation(string tenantId)
    {
        var quota = GetQuota(tenantId);
        if (quota?.MaxTopics is null) return QuotaCheckResult.Ok();

        var tracker = GetTracker(tenantId);
        if (tracker.TopicCount >= quota.MaxTopics.Value)
        {
            var msg = $"Tenant '{tenantId}' reached max topic quota ({quota.MaxTopics.Value}).";
            return HandleExceeded(tenantId, "topics", msg, quota.Enforcement);
        }
        return QuotaCheckResult.Ok();
    }

    public QuotaCheckResult CheckPublish(string tenantId, long additionalBytes)
    {
        var quota = GetQuota(tenantId);
        if (quota is null) return QuotaCheckResult.Ok();

        // Storage check
        if (quota.MaxStorageBytes.HasValue)
        {
            var tracker = GetTracker(tenantId);
            if (tracker.StorageBytes + additionalBytes > quota.MaxStorageBytes.Value)
            {
                var msg = $"Tenant '{tenantId}' would exceed storage quota ({quota.MaxStorageBytes.Value} bytes).";
                return HandleExceeded(tenantId, "storage", msg, quota.Enforcement);
            }
        }

        // Message rate check
        if (quota.MaxMessagesPerSecond.HasValue)
        {
            var tracker = GetTracker(tenantId);
            if (tracker.EstimateMessagesPerSecond() >= quota.MaxMessagesPerSecond.Value)
            {
                var msg = $"Tenant '{tenantId}' exceeded message rate quota ({quota.MaxMessagesPerSecond.Value} msg/s).";
                return HandleExceeded(tenantId, "mps", msg, quota.Enforcement);
            }
        }

        return QuotaCheckResult.Ok();
    }

    public QuotaCheckResult CheckConsumerGroupCreation(string tenantId)
    {
        var quota = GetQuota(tenantId);
        if (quota?.MaxConsumerGroups is null) return QuotaCheckResult.Ok();

        var tracker = GetTracker(tenantId);
        if (tracker.ConsumerGroupCount >= quota.MaxConsumerGroups.Value)
        {
            var msg = $"Tenant '{tenantId}' reached max consumer group quota ({quota.MaxConsumerGroups.Value}).";
            return HandleExceeded(tenantId, "consumerGroups", msg, quota.Enforcement);
        }
        return QuotaCheckResult.Ok();
    }

    // ── Internals ─────────────────────────────────────────────────────────

    private QuotaCheckResult HandleExceeded(string tenantId, string resource, string message, QuotaEnforcement enforcement)
    {
        if (enforcement == QuotaEnforcement.Soft)
        {
            OnSoftLimitBreached?.Invoke(tenantId, resource, message);
            return QuotaCheckResult.Ok(); // allow but warn
        }
        return QuotaCheckResult.Exceeded(resource, message, enforcement);
    }

    private TenantUsageTracker GetTracker(string tenantId) =>
        _trackers.GetOrAdd(tenantId, _ => new TenantUsageTracker());

    // ── Per-Tenant Usage Tracker ──────────────────────────────────────────

    private sealed class TenantUsageTracker
    {
        public int  TopicCount;
        public long StorageBytes;
        public int  ConsumerGroupCount;
        public long MessageCount;
        public long LastMessageTicks;

        // Simple sliding-window estimate: messages in last second
        private long _windowStart;
        private long _windowMessages;

        public double EstimateMessagesPerSecond()
        {
            long now   = Environment.TickCount64;
            long count = Interlocked.Read(ref MessageCount);

            if (_windowStart == 0 || now - _windowStart > 1000)
            {
                long prev = _windowMessages;
                _windowMessages = count;
                _windowStart    = now;
                return count - prev;
            }

            long elapsed = now - _windowStart;
            if (elapsed <= 0) return 0;
            return (count - _windowMessages) * 1000.0 / elapsed;
        }
    }
}
