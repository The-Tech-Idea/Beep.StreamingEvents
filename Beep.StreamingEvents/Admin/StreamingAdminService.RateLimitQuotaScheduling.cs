using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.RateLimiting;
using TheTechIdea.Beep.StreamandEvents.Scheduling;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // ── Optional Phase 9 services ─────────────────────────────────────────

    private IStreamRateLimiter        _rateLimiter;
    private QuotaEnforcementService   _quotaService;
    private IMessageScheduler         _scheduler;

    /// <summary>Wire rate-limiting, quota, and scheduling services.</summary>
    /// <remarks>
    /// <para><b>R3-P5-04 AR-2:</b> If any of the three services is null at call time,
    /// the corresponding admin operations return <c>501 Not Implemented</c> silently.
    /// Consider logging a <c>Warning</c> during startup when optional services are absent
    /// so operators can distinguish "not wired" from "runtime failure".</para>
    /// </remarks>
    public void SetRateLimitQuotaSchedulingServices(
        IStreamRateLimiter      rateLimiter,
        QuotaEnforcementService quotaService,
        IMessageScheduler       scheduler)
    {
        _rateLimiter  = rateLimiter;
        _quotaService = quotaService;
        _scheduler    = scheduler;
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Rate Limiting
    // ═══════════════════════════════════════════════════════════════════════

    public Task<OperationResult<RateLimitConfigDto>> GetRateLimitAsync(
        string clientId, string topic, CancellationToken ct = default)
    {
        if (_rateLimiter is null)
            return Task.FromResult(OperationResult<RateLimitConfigDto>.Fail("Rate limiter not configured.", 501));

        var config = _rateLimiter.GetConfig(clientId, topic);
        if (config is null)
            return Task.FromResult(OperationResult<RateLimitConfigDto>.NotFound(
                $"No rate limit for client '{clientId}' on topic '{topic}'."));

        return Task.FromResult(OperationResult<RateLimitConfigDto>.Ok(new RateLimitConfigDto
        {
            ClientId             = clientId,
            Topic                = topic,
            MaxMessagesPerSecond = config.MaxMessagesPerSecond,
            MaxBytesPerSecond    = config.MaxBytesPerSecond,
            BurstMultiplier      = config.BurstMultiplier,
            WindowSizeSeconds    = config.WindowSizeSeconds
        }));
    }

    public Task<OperationResult<RateLimitConfigDto>> SetRateLimitAsync(
        SetRateLimitViewModel vm, CancellationToken ct = default)
    {
        if (_rateLimiter is null)
            return Task.FromResult(OperationResult<RateLimitConfigDto>.Fail("Rate limiter not configured.", 501));
        if (string.IsNullOrWhiteSpace(vm?.ClientId))
            return Task.FromResult(OperationResult<RateLimitConfigDto>.Fail("ClientId is required.", 400));

        var config = new RateLimitConfig
        {
            MaxMessagesPerSecond = vm.MaxMessagesPerSecond,
            MaxBytesPerSecond    = vm.MaxBytesPerSecond,
            BurstMultiplier      = vm.BurstMultiplier,
            WindowSizeSeconds    = vm.WindowSizeSeconds
        };

        _rateLimiter.SetConfig(vm.ClientId, vm.Topic ?? "*", config);

        return Task.FromResult(OperationResult<RateLimitConfigDto>.Ok(new RateLimitConfigDto
        {
            ClientId             = vm.ClientId,
            Topic                = vm.Topic ?? "*",
            MaxMessagesPerSecond = config.MaxMessagesPerSecond,
            MaxBytesPerSecond    = config.MaxBytesPerSecond,
            BurstMultiplier      = config.BurstMultiplier,
            WindowSizeSeconds    = config.WindowSizeSeconds
        }));
    }

    public Task<OperationResult<bool>> RemoveRateLimitAsync(
        string clientId, string topic, CancellationToken ct = default)
    {
        if (_rateLimiter is null)
            return Task.FromResult(OperationResult<bool>.Fail("Rate limiter not configured.", 501));

        _rateLimiter.RemoveConfig(clientId, topic);
        return Task.FromResult(OperationResult<bool>.Ok(true));
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Quotas
    // ═══════════════════════════════════════════════════════════════════════

    public Task<OperationResult<TenantQuotaDto>> GetTenantQuotaAsync(
        string tenantId, CancellationToken ct = default)
    {
        if (_quotaService is null)
            return Task.FromResult(OperationResult<TenantQuotaDto>.Fail("Quota service not configured.", 501));

        var quota = _quotaService.GetQuota(tenantId);
        if (quota is null)
            return Task.FromResult(OperationResult<TenantQuotaDto>.NotFound(
                $"No quota defined for tenant '{tenantId}'."));

        return Task.FromResult(OperationResult<TenantQuotaDto>.Ok(MapQuotaDto(quota)));
    }

    public Task<OperationResult<TenantQuotaDto>> SetTenantQuotaAsync(
        SetTenantQuotaViewModel vm, CancellationToken ct = default)
    {
        if (_quotaService is null)
            return Task.FromResult(OperationResult<TenantQuotaDto>.Fail("Quota service not configured.", 501));
        if (string.IsNullOrWhiteSpace(vm?.TenantId))
            return Task.FromResult(OperationResult<TenantQuotaDto>.Fail("TenantId is required.", 400));

        var enforcement = Enum.TryParse<QuotaEnforcement>(vm.Enforcement, true, out var e)
            ? e : QuotaEnforcement.Hard;

        var quota = new TenantQuota
        {
            TenantId             = vm.TenantId,
            MaxTopics            = vm.MaxTopics,
            MaxPartitionsPerTopic = vm.MaxPartitionsPerTopic,
            MaxStorageBytes      = vm.MaxStorageBytes,
            MaxMessagesPerSecond = vm.MaxMessagesPerSecond,
            MaxConsumerGroups    = vm.MaxConsumerGroups,
            Enforcement          = enforcement
        };

        _quotaService.SetQuota(quota);
        return Task.FromResult(OperationResult<TenantQuotaDto>.Ok(MapQuotaDto(quota)));
    }

    public Task<OperationResult<TenantUsageDto>> GetTenantUsageAsync(
        string tenantId, CancellationToken ct = default)
    {
        if (_quotaService is null)
            return Task.FromResult(OperationResult<TenantUsageDto>.Fail("Quota service not configured.", 501));

        var usage = _quotaService.GetUsage(tenantId);
        return Task.FromResult(OperationResult<TenantUsageDto>.Ok(new TenantUsageDto
        {
            TenantId                = usage.TenantId,
            TopicCount              = usage.TopicCount,
            StorageBytes            = usage.StorageBytes,
            CurrentMessagesPerSecond = usage.CurrentMessagesPerSecond,
            ConsumerGroupCount      = usage.ConsumerGroupCount,
            UsagePercentages        = usage.UsagePercentages
        }));
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Scheduling
    // ═══════════════════════════════════════════════════════════════════════

    public async Task<OperationResult<IReadOnlyList<ScheduledMessageDto>>> ListScheduledMessagesAsync(
        string topic, CancellationToken ct = default)
    {
        if (_scheduler is null)
            return OperationResult<IReadOnlyList<ScheduledMessageDto>>.Fail("Scheduler not configured.", 501);

        var pending = await _scheduler.ListPendingAsync(topic, ct).ConfigureAwait(false);
        IReadOnlyList<ScheduledMessageDto> dtos = pending.Select(MapScheduledDto).ToList();
        return OperationResult<IReadOnlyList<ScheduledMessageDto>>.Ok(dtos);
    }

    public async Task<OperationResult<bool>> CancelScheduledMessageAsync(
        string scheduleId, CancellationToken ct = default)
    {
        if (_scheduler is null)
            return OperationResult<bool>.Fail("Scheduler not configured.", 501);

        var cancelled = await _scheduler.CancelAsync(scheduleId, ct).ConfigureAwait(false);
        return cancelled
            ? OperationResult<bool>.Ok(true)
            : OperationResult<bool>.NotFound($"Scheduled message '{scheduleId}' not found or already delivered.");
    }

    // ── Mappers ───────────────────────────────────────────────────────────

    private static TenantQuotaDto MapQuotaDto(TenantQuota q) => new()
    {
        TenantId             = q.TenantId,
        MaxTopics            = q.MaxTopics,
        MaxPartitionsPerTopic = q.MaxPartitionsPerTopic,
        MaxStorageBytes      = q.MaxStorageBytes,
        MaxMessagesPerSecond = q.MaxMessagesPerSecond,
        MaxConsumerGroups    = q.MaxConsumerGroups,
        Enforcement          = q.Enforcement.ToString()
    };

    private static ScheduledMessageDto MapScheduledDto(ScheduledMessage m) => new()
    {
        ScheduleId   = m.ScheduleId,
        Topic        = m.Topic,
        EventId      = m.EventId,
        DeliverAt    = m.DeliverAt,
        CreatedAt    = m.CreatedAt,
        Status       = m.Status.ToString(),
        PartitionKey = m.PartitionKey
    };
}
