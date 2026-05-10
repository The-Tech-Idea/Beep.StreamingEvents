using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Schema;

public sealed class SchemaEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleLoad(LoadSchemasAction action, IDispatcher dispatcher)
    {
        var result = await client.GetSchemasAsync(action.Page, action.PageSize).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadSchemasSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadSchemasFailedAction(result.ErrorMessage ?? "Failed to load schemas"));
    }

    [EffectMethod]
    public async Task HandleLoadDetail(LoadSchemaDetailAction action, IDispatcher dispatcher)
    {
        var result = await client.GetSchemaDetailAsync(action.Subject, action.Version).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadSchemaDetailSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadSchemaDetailFailedAction(result.ErrorMessage ?? "Failed to load schema detail"));
    }

    [EffectMethod]
    public async Task HandleRegister(RegisterSchemaAction action, IDispatcher dispatcher)
    {
        var result = await client.RegisterSchemaAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new RegisterSchemaSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new RegisterSchemaFailedAction(result.ErrorMessage ?? "Failed to register schema"));
    }

    [EffectMethod]
    public async Task HandleDelete(DeleteSchemaAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteSchemaAsync(action.Subject, action.Version).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeleteSchemaSuccessAction(action.Subject, action.Version));
        else
            dispatcher.Dispatch(new DeleteSchemaFailedAction(result.ErrorMessage ?? "Failed to delete schema"));
    }

    [EffectMethod]
    public async Task HandleValidate(ValidateSchemaAction action, IDispatcher dispatcher)
    {
        var result = await client.ValidateSchemaAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new ValidateSchemaSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new ValidateSchemaFailedAction(result.ErrorMessage ?? "Failed to validate schema"));
    }
}
