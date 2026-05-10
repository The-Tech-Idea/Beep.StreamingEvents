using Beep.StreamingEvents.Web.Contracts.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Connectors;

public sealed class ConnectorsEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleLoad(LoadConnectorsAction _, IDispatcher dispatcher)
    {
        var result = await client.ListConnectorsAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadConnectorsSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadConnectorsFailedAction(result.ErrorMessage ?? "Failed to load connectors"));
    }

    [EffectMethod]
    public async Task HandleLoadDetail(LoadConnectorDetailAction action, IDispatcher dispatcher)
    {
        var result = await client.GetConnectorStatusAsync(action.Name).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadConnectorDetailSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadConnectorDetailFailedAction(result.ErrorMessage ?? "Failed to load connector detail"));
    }

    [EffectMethod]
    public async Task HandleCreate(CreateConnectorAction action, IDispatcher dispatcher)
    {
        var result = await client.CreateConnectorAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new CreateConnectorSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new CreateConnectorFailedAction(result.ErrorMessage ?? "Failed to create connector"));
    }

    [EffectMethod]
    public async Task HandleDelete(DeleteConnectorAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteConnectorAsync(action.Name).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeleteConnectorSuccessAction(action.Name));
        else
            dispatcher.Dispatch(new DeleteConnectorFailedAction(result.ErrorMessage ?? "Failed to delete connector"));
    }

    [EffectMethod]
    public async Task HandlePause(PauseConnectorAction action, IDispatcher dispatcher)
    {
        var result = await client.PauseConnectorAsync(action.Name).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new PauseConnectorSuccessAction(action.Name));
            dispatcher.Dispatch(new LoadConnectorsAction());
        }
        else
            dispatcher.Dispatch(new ConnectorActionFailedAction(result.ErrorMessage ?? "Failed to pause connector"));
    }

    [EffectMethod]
    public async Task HandleResume(ResumeConnectorAction action, IDispatcher dispatcher)
    {
        var result = await client.ResumeConnectorAsync(action.Name).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new ResumeConnectorSuccessAction(action.Name));
            dispatcher.Dispatch(new LoadConnectorsAction());
        }
        else
            dispatcher.Dispatch(new ConnectorActionFailedAction(result.ErrorMessage ?? "Failed to resume connector"));
    }

    [EffectMethod]
    public async Task HandleRestart(RestartConnectorAction action, IDispatcher dispatcher)
    {
        var result = await client.RestartConnectorAsync(action.Name).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new RestartConnectorSuccessAction(action.Name));
            dispatcher.Dispatch(new LoadConnectorsAction());
        }
        else
            dispatcher.Dispatch(new ConnectorActionFailedAction(result.ErrorMessage ?? "Failed to restart connector"));
    }

    [EffectMethod]
    public async Task HandleLoadTypes(LoadConnectorTypesAction _, IDispatcher dispatcher)
    {
        var result = await client.GetConnectorTypesAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadConnectorTypesSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadConnectorTypesFailedAction(result.ErrorMessage ?? "Failed to load connector types"));
    }
}
