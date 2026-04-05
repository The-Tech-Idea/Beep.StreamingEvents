using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.RateLimits;

public static class RateLimitsReducers
{
    // ── Rate Limits ──────────────────────────────────────────────────────────
    [ReducerMethod]
    public static RateLimitsState OnLoadRL(RateLimitsState state, LoadRateLimitAction _) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static RateLimitsState OnLoadRLSuccess(RateLimitsState state, LoadRateLimitSuccessAction action) =>
        state with { IsLoading = false, SelectedLimit = action.Config };

    [ReducerMethod]
    public static RateLimitsState OnLoadRLFailed(RateLimitsState state, LoadRateLimitFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static RateLimitsState OnSetRL(RateLimitsState state, SetRateLimitAction _) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static RateLimitsState OnSetRLSuccess(RateLimitsState state, SetRateLimitSuccessAction action) =>
        state with { IsLoading = false, SelectedLimit = action.Config };

    [ReducerMethod]
    public static RateLimitsState OnSetRLFailed(RateLimitsState state, SetRateLimitFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static RateLimitsState OnRemoveRLSuccess(RateLimitsState state, RemoveRateLimitSuccessAction _) =>
        state with { SelectedLimit = null };

    [ReducerMethod]
    public static RateLimitsState OnRemoveRLFailed(RateLimitsState state, RemoveRateLimitFailedAction action) =>
        state with { Error = action.Error };

    // ── Quotas ───────────────────────────────────────────────────────────────
    [ReducerMethod]
    public static RateLimitsState OnLoadQuota(RateLimitsState state, LoadTenantQuotaAction _) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static RateLimitsState OnLoadQuotaSuccess(RateLimitsState state, LoadTenantQuotaSuccessAction action) =>
        state with { IsLoading = false, SelectedQuota = action.Quota };

    [ReducerMethod]
    public static RateLimitsState OnLoadQuotaFailed(RateLimitsState state, LoadTenantQuotaFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static RateLimitsState OnSetQuota(RateLimitsState state, SetTenantQuotaAction _) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static RateLimitsState OnSetQuotaSuccess(RateLimitsState state, SetTenantQuotaSuccessAction action) =>
        state with { IsLoading = false, SelectedQuota = action.Quota };

    [ReducerMethod]
    public static RateLimitsState OnSetQuotaFailed(RateLimitsState state, SetTenantQuotaFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static RateLimitsState OnLoadUsage(RateLimitsState state, LoadTenantUsageAction _) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static RateLimitsState OnLoadUsageSuccess(RateLimitsState state, LoadTenantUsageSuccessAction action) =>
        state with { IsLoading = false, SelectedUsage = action.Usage };

    [ReducerMethod]
    public static RateLimitsState OnLoadUsageFailed(RateLimitsState state, LoadTenantUsageFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    // ── Scheduling ───────────────────────────────────────────────────────────
    [ReducerMethod]
    public static RateLimitsState OnLoadSched(RateLimitsState state, LoadScheduledMessagesAction _) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static RateLimitsState OnLoadSchedSuccess(RateLimitsState state, LoadScheduledMessagesSuccessAction action) =>
        state with { IsLoading = false, ScheduledMessages = action.Messages };

    [ReducerMethod]
    public static RateLimitsState OnLoadSchedFailed(RateLimitsState state, LoadScheduledMessagesFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static RateLimitsState OnCancelSchedSuccess(RateLimitsState state, CancelScheduledMessageSuccessAction action) =>
        state with { ScheduledMessages = state.ScheduledMessages?.Where(m => m.ScheduleId != action.ScheduleId).ToList() };

    [ReducerMethod]
    public static RateLimitsState OnCancelSchedFailed(RateLimitsState state, CancelScheduledMessageFailedAction action) =>
        state with { Error = action.Error };
}
