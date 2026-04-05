using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Reliability;

public static class ReliabilityReducers
{
    // DLQ load
    [ReducerMethod(typeof(LoadDlqAction))]
    public static ReliabilityState OnLoadDlq(ReliabilityState state) =>
        state with { IsLoadingDlq = true, Error = null };

    [ReducerMethod]
    public static ReliabilityState OnLoadDlqSuccess(ReliabilityState state, LoadDlqSuccessAction action) =>
        state with { IsLoadingDlq = false, DlqEntries = action.Entries };

    [ReducerMethod]
    public static ReliabilityState OnLoadDlqFailed(ReliabilityState state, LoadDlqFailedAction action) =>
        state with { IsLoadingDlq = false, Error = action.Error };

    // DLQ replay
    [ReducerMethod(typeof(ReplayDlqEntryAction))]
    public static ReliabilityState OnReplay(ReliabilityState state) =>
        state with { IsReplaying = true, Error = null };

    [ReducerMethod(typeof(ReplayDlqEntrySuccessAction))]
    public static ReliabilityState OnReplaySuccess(ReliabilityState state) =>
        state with { IsReplaying = false };

    [ReducerMethod]
    public static ReliabilityState OnReplayFailed(ReliabilityState state, ReplayDlqEntryFailedAction action) =>
        state with { IsReplaying = false, Error = action.Error };

    // DLQ purge
    [ReducerMethod(typeof(PurgeDlqSuccessAction))]
    public static ReliabilityState OnPurgeSuccess(ReliabilityState state) =>
        state with { DlqEntries = null };

    [ReducerMethod]
    public static ReliabilityState OnPurgeFailed(ReliabilityState state, PurgeDlqFailedAction action) =>
        state with { Error = action.Error };

    // Sagas
    [ReducerMethod(typeof(LoadSagasAction))]
    public static ReliabilityState OnLoadSagas(ReliabilityState state) =>
        state with { IsLoadingSagas = true, Error = null };

    [ReducerMethod]
    public static ReliabilityState OnLoadSagasSuccess(ReliabilityState state, LoadSagasSuccessAction action) =>
        state with { IsLoadingSagas = false, SagaInstances = action.Instances };

    [ReducerMethod]
    public static ReliabilityState OnLoadSagasFailed(ReliabilityState state, LoadSagasFailedAction action) =>
        state with { IsLoadingSagas = false, Error = action.Error };

    [ReducerMethod]
    public static ReliabilityState OnLoadSagaDetailSuccess(ReliabilityState state, LoadSagaDetailSuccessAction action) =>
        state with { SelectedSaga = action.Saga };

    [ReducerMethod]
    public static ReliabilityState OnLoadSagaDetailFailed(ReliabilityState state, LoadSagaDetailFailedAction action) =>
        state with { Error = action.Error };

    // Outbox
    [ReducerMethod(typeof(LoadOutboxAction))]
    public static ReliabilityState OnLoadOutbox(ReliabilityState state) =>
        state with { IsLoadingOutbox = true, Error = null };

    [ReducerMethod]
    public static ReliabilityState OnLoadOutboxSuccess(ReliabilityState state, LoadOutboxSuccessAction action) =>
        state with { IsLoadingOutbox = false, OutboxEntries = action.Entries };

    [ReducerMethod]
    public static ReliabilityState OnLoadOutboxFailed(ReliabilityState state, LoadOutboxFailedAction action) =>
        state with { IsLoadingOutbox = false, Error = action.Error };

    // ── SignalR push: append live DLQ alert, keep last 50 ────────────────────
    [ReducerMethod]
    public static ReliabilityState OnPushDlqAlert(ReliabilityState state, PushDlqAlertAction action)
    {
        var alerts = state.LiveDlqAlerts.Append(action.Alert).TakeLast(50).ToList().AsReadOnly();
        return state with { LiveDlqAlerts = alerts };
    }
}
