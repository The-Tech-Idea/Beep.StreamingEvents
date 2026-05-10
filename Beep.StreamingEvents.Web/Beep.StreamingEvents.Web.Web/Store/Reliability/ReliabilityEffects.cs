using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Reliability;

public sealed class ReliabilityEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleLoadDlq(LoadDlqAction action, IDispatcher dispatcher)
    {
        var result = await client.GetDlqEntriesAsync(action.Page, action.PageSize).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadDlqSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadDlqFailedAction(result.ErrorMessage ?? "Failed to load DLQ entries"));
    }

    [EffectMethod]
    public async Task HandleReplay(ReplayDlqEntryAction action, IDispatcher dispatcher)
    {
        var result = await client.ReplayDlqEntryAsync(action.EntryId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new ReplayDlqEntrySuccessAction(action.EntryId));
        else
            dispatcher.Dispatch(new ReplayDlqEntryFailedAction(result.ErrorMessage ?? "Failed to replay DLQ entry"));
    }

    [EffectMethod]
    public async Task HandlePurgeDlq(PurgeDlqAction action, IDispatcher dispatcher)
    {
        var result = await client.PurgeDlqAsync().ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new PurgeDlqSuccessAction());
        else
            dispatcher.Dispatch(new PurgeDlqFailedAction(result.ErrorMessage ?? "Failed to purge DLQ"));
    }

    [EffectMethod]
    public async Task HandleLoadSagas(LoadSagasAction action, IDispatcher dispatcher)
    {
        var result = await client.GetSagaInstancesAsync(action.Page, action.PageSize).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadSagasSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadSagasFailedAction(result.ErrorMessage ?? "Failed to load sagas"));
    }

    [EffectMethod]
    public async Task HandleLoadSagaDetail(LoadSagaDetailAction action, IDispatcher dispatcher)
    {
        var result = await client.GetSagaDetailAsync(action.SagaId).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadSagaDetailSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadSagaDetailFailedAction(result.ErrorMessage ?? "Failed to load saga detail"));
    }

    [EffectMethod]
    public async Task HandleCompensateSaga(CompensateSagaAction action, IDispatcher dispatcher)
    {
        var result = await client.CompensateSagaAsync(action.SagaId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new CompensateSagaSuccessAction(action.SagaId));
        else
            dispatcher.Dispatch(new CompensateSagaFailedAction(result.ErrorMessage ?? "Failed to compensate saga"));
    }

    [EffectMethod]
    public async Task HandleLoadOutbox(LoadOutboxAction action, IDispatcher dispatcher)
    {
        var result = await client.GetOutboxEntriesAsync(action.Page, action.PageSize).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadOutboxSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadOutboxFailedAction(result.ErrorMessage ?? "Failed to load outbox entries"));
    }
}
