using Beep.StreamingEvents.Web.Contracts.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.RateLimits;

public sealed class RateLimitsEffects(IStreamingAdminClient client)
{
    // ── Rate Limits ──────────────────────────────────────────────────────────
    [EffectMethod]
    public async Task HandleLoadRL(LoadRateLimitAction action, IDispatcher dispatcher)
    {
        var result = await client.GetRateLimitAsync(action.ClientId, action.Topic).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadRateLimitSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadRateLimitFailedAction(result.ErrorMessage ?? "Failed to load rate limit"));
    }

    [EffectMethod]
    public async Task HandleSetRL(SetRateLimitAction action, IDispatcher dispatcher)
    {
        var result = await client.SetRateLimitAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new SetRateLimitSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new SetRateLimitFailedAction(result.ErrorMessage ?? "Failed to set rate limit"));
    }

    [EffectMethod]
    public async Task HandleRemoveRL(RemoveRateLimitAction action, IDispatcher dispatcher)
    {
        var result = await client.RemoveRateLimitAsync(action.ClientId, action.Topic).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new RemoveRateLimitSuccessAction());
        else
            dispatcher.Dispatch(new RemoveRateLimitFailedAction(result.ErrorMessage ?? "Failed to remove rate limit"));
    }

    // ── Quotas ───────────────────────────────────────────────────────────────
    [EffectMethod]
    public async Task HandleLoadQuota(LoadTenantQuotaAction action, IDispatcher dispatcher)
    {
        var result = await client.GetTenantQuotaAsync(action.TenantId).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadTenantQuotaSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadTenantQuotaFailedAction(result.ErrorMessage ?? "Failed to load tenant quota"));
    }

    [EffectMethod]
    public async Task HandleSetQuota(SetTenantQuotaAction action, IDispatcher dispatcher)
    {
        var result = await client.SetTenantQuotaAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new SetTenantQuotaSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new SetTenantQuotaFailedAction(result.ErrorMessage ?? "Failed to set tenant quota"));
    }

    [EffectMethod]
    public async Task HandleLoadUsage(LoadTenantUsageAction action, IDispatcher dispatcher)
    {
        var result = await client.GetTenantUsageAsync(action.TenantId).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadTenantUsageSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadTenantUsageFailedAction(result.ErrorMessage ?? "Failed to load tenant usage"));
    }

    // ── Scheduling ───────────────────────────────────────────────────────────
    [EffectMethod]
    public async Task HandleLoadSched(LoadScheduledMessagesAction action, IDispatcher dispatcher)
    {
        var result = await client.ListScheduledMessagesAsync(action.Topic).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadScheduledMessagesSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadScheduledMessagesFailedAction(result.ErrorMessage ?? "Failed to load scheduled messages"));
    }

    [EffectMethod]
    public async Task HandleCancelSched(CancelScheduledMessageAction action, IDispatcher dispatcher)
    {
        var result = await client.CancelScheduledMessageAsync(action.ScheduleId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new CancelScheduledMessageSuccessAction(action.ScheduleId));
        else
            dispatcher.Dispatch(new CancelScheduledMessageFailedAction(result.ErrorMessage ?? "Failed to cancel scheduled message"));
    }
}
