using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services;

// ── Domain record ─────────────────────────────────────────────────────────────

/// <summary>
/// CLI-side tracking record for a tenant.  Held in <see cref="TenantLifecycleService"/>
/// so that suspended and retired tenants remain queryable even after the underlying
/// registry entry is removed.
/// </summary>
public sealed class TenantRecord
{
    public string            TenantId         { get; set; } = string.Empty;
    public string            TenantName       { get; set; } = string.Empty;
    /// <summary>"Active", "Suspended", or "Retired".</summary>
    public string            Status           { get; set; } = "Active";
    /// <summary>"Free", "Standard", or "Premium".</summary>
    public string            Tier             { get; set; } = "Standard";
    public DateTimeOffset    RegisteredAt     { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset?   SuspendedAt      { get; set; }
    public string?           SuspensionReason { get; set; }
    public TenantQuotaPolicy Quota            { get; set; } = TenantQuotaPolicy.Default;
}

// ── Service ───────────────────────────────────────────────────────────────────

/// <summary>
/// Orchestrates tenant lifecycle operations.
/// Delegates to <see cref="ITenantStreamRegistry"/> for actual state persistence and
/// maintains its own tracking dictionary so that <em>all</em> tenants (including
/// suspended and retired ones) remain visible to CLI commands.
/// </summary>
public sealed class TenantLifecycleService
{
    private readonly ITenantStreamRegistry _registry;

    private readonly ConcurrentDictionary<string, TenantRecord> _records
        = new(StringComparer.OrdinalIgnoreCase);

    public TenantLifecycleService(ITenantStreamRegistry registry)
        => _registry = registry;

    // ── Registration ──────────────────────────────────────────────────────────

    /// <summary>
    /// Registers a new tenant.  Returns <c>false</c> if the tenant ID already exists.
    /// </summary>
    public async Task<bool> RegisterAsync(
        string tenantId,
        string? tenantName,
        string tier,
        CancellationToken ct = default)
    {
        if (_records.ContainsKey(tenantId))
            return false;

        var quota = tier switch
        {
            "Free"    => new TenantQuotaPolicy
            {
                MaxPublishRatePerSecond    = 100,
                MaxConsumeRatePerSecond    = 100,
                MaxChannelCapacityPerTopic = 1_000,
                MaxTopicsAllowed           = 10,
                MaxConcurrentConsumers     = 5,
                MessageSizeLimitBytes      = 1 * 1024 * 1024
            },
            "Premium" => TenantQuotaPolicy.Unlimited,
            _         => TenantQuotaPolicy.Default // Standard
        };

        var ctx = new TenantStreamContext
        {
            TenantId   = tenantId,
            TenantName = tenantName,
            IsActive   = true,
            CreatedAt  = DateTimeOffset.UtcNow,
            Quota      = quota
        };

        await _registry.RegisterAsync(ctx, ct).ConfigureAwait(false);

        var record = new TenantRecord
        {
            TenantId     = tenantId,
            TenantName   = tenantName ?? tenantId,
            Status       = "Active",
            Tier         = tier,
            RegisteredAt = ctx.CreatedAt,
            Quota        = quota
        };

        _records[tenantId] = record;
        return true;
    }

    // ── Queries ───────────────────────────────────────────────────────────────

    public IReadOnlyList<TenantRecord> GetAll()
        => _records.Values.OrderBy(r => r.RegisteredAt).ToList();

    public TenantRecord? Get(string tenantId)
        => _records.TryGetValue(tenantId, out var r) ? r : null;

    public Task<TenantStreamContext?> GetContextAsync(string tenantId, CancellationToken ct = default)
        => _registry.GetAsync(tenantId, ct);

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    /// <summary>Suspends a tenant. Returns <c>false</c> if tenant not found.</summary>
    public async Task<bool> SuspendAsync(
        string tenantId,
        string reason,
        CancellationToken ct = default)
    {
        if (!_records.TryGetValue(tenantId, out var record))
            return false;

        await _registry.SuspendAsync(tenantId, reason, ct).ConfigureAwait(false);

        record.Status           = "Suspended";
        record.SuspendedAt      = DateTimeOffset.UtcNow;
        record.SuspensionReason = reason;
        return true;
    }

    /// <summary>Activates a tenant. Returns <c>false</c> if tenant not found.</summary>
    public async Task<bool> ActivateAsync(string tenantId, CancellationToken ct = default)
    {
        if (!_records.TryGetValue(tenantId, out var record))
            return false;

        await _registry.ActivateAsync(tenantId, ct).ConfigureAwait(false);

        record.Status           = "Active";
        record.SuspendedAt      = null;
        record.SuspensionReason = null;
        return true;
    }

    /// <summary>
    /// Executes the 5-step retire workflow and removes the tenant.
    /// Returns <c>false</c> if tenant not found.
    /// </summary>
    public async Task<bool> RetireAsync(
        string tenantId,
        Action<int, string?>? stepCallback = null,
        CancellationToken ct = default)
    {
        if (!_records.TryGetValue(tenantId, out var record))
            return false;

        // Step 0 — suspend active consumers (simulated)
        ct.ThrowIfCancellationRequested();
        stepCallback?.Invoke(0, null);
        await Task.Delay(50, ct).ConfigureAwait(false);

        // Step 1 — drain consumer groups (simulated)
        ct.ThrowIfCancellationRequested();
        stepCallback?.Invoke(1, "0 remaining");
        await Task.Delay(50, ct).ConfigureAwait(false);

        // Step 2 — archive stream data (skipped — not configured)
        ct.ThrowIfCancellationRequested();
        stepCallback?.Invoke(2, "archive-enabled: false, skipping");
        await Task.Delay(30, ct).ConfigureAwait(false);

        // Step 3 — delete streams (simulated)
        ct.ThrowIfCancellationRequested();
        stepCallback?.Invoke(3, $"namespace {tenantId}/");
        await Task.Delay(50, ct).ConfigureAwait(false);

        // Step 4 — remove from registry
        ct.ThrowIfCancellationRequested();
        await _registry.RetireAsync(tenantId, ct).ConfigureAwait(false);
        record.Status = "Retired";
        stepCallback?.Invoke(4, null);

        return true;
    }

    // ── Event stream ──────────────────────────────────────────────────────────

    public IAsyncEnumerable<TenantStreamEvent> StreamEventsAsync(CancellationToken ct)
        => _registry.StreamLifecycleEventsAsync(ct);
}
