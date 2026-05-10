using Beep.StreamingEvents.Web.Contracts.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Functions;

public sealed class FunctionsEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleLoad(LoadFunctionsAction _, IDispatcher dispatcher)
    {
        var result = await client.ListFunctionsAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadFunctionsSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadFunctionsFailedAction(result.ErrorMessage ?? "Failed to load functions"));
    }

    [EffectMethod]
    public async Task HandleDetail(LoadFunctionDetailAction action, IDispatcher dispatcher)
    {
        var result = await client.GetFunctionStatusAsync(action.Name).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadFunctionDetailSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadFunctionDetailFailedAction(result.ErrorMessage ?? "Failed to load function detail"));
    }

    [EffectMethod]
    public async Task HandleDeploy(DeployFunctionAction action, IDispatcher dispatcher)
    {
        var result = await client.DeployFunctionAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
        {
            dispatcher.Dispatch(new DeployFunctionSuccessAction(result.Value));
            dispatcher.Dispatch(new LoadFunctionsAction());
        }
        else
            dispatcher.Dispatch(new DeployFunctionFailedAction(result.ErrorMessage ?? "Failed to deploy function"));
    }

    [EffectMethod]
    public async Task HandleStart(StartFunctionAction action, IDispatcher dispatcher)
    {
        var result = await client.StartFunctionAsync(action.Name).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new StartFunctionSuccessAction());
            dispatcher.Dispatch(new LoadFunctionsAction());
        }
        else
            dispatcher.Dispatch(new StartFunctionFailedAction(result.ErrorMessage ?? "Failed to start function"));
    }

    [EffectMethod]
    public async Task HandleStop(StopFunctionAction action, IDispatcher dispatcher)
    {
        var result = await client.StopFunctionAsync(action.Name).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new StopFunctionSuccessAction());
            dispatcher.Dispatch(new LoadFunctionsAction());
        }
        else
            dispatcher.Dispatch(new StopFunctionFailedAction(result.ErrorMessage ?? "Failed to stop function"));
    }

    [EffectMethod]
    public async Task HandlePause(PauseFunctionAction action, IDispatcher dispatcher)
    {
        var result = await client.PauseFunctionAsync(action.Name).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new PauseFunctionSuccessAction());
            dispatcher.Dispatch(new LoadFunctionsAction());
        }
        else
            dispatcher.Dispatch(new PauseFunctionFailedAction(result.ErrorMessage ?? "Failed to pause function"));
    }

    [EffectMethod]
    public async Task HandleResume(ResumeFunctionAction action, IDispatcher dispatcher)
    {
        var result = await client.ResumeFunctionAsync(action.Name).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new ResumeFunctionSuccessAction());
            dispatcher.Dispatch(new LoadFunctionsAction());
        }
        else
            dispatcher.Dispatch(new ResumeFunctionFailedAction(result.ErrorMessage ?? "Failed to resume function"));
    }

    [EffectMethod]
    public async Task HandleDelete(DeleteFunctionAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteFunctionAsync(action.Name).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeleteFunctionSuccessAction(action.Name));
        else
            dispatcher.Dispatch(new DeleteFunctionFailedAction(result.ErrorMessage ?? "Failed to delete function"));
    }
}
