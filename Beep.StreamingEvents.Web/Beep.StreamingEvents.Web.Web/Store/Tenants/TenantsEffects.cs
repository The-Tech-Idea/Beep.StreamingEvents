using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Tenants;

public sealed class TenantsEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleLoad(LoadTenantsAction action, IDispatcher dispatcher)
    {
        var result = await client.GetTenantsAsync(action.Page, action.PageSize).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadTenantsSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadTenantsFailedAction(result.ErrorMessage ?? "Failed to load tenants"));
    }

    [EffectMethod]
    public async Task HandleCreate(CreateTenantAction action, IDispatcher dispatcher)
    {
        var result = await client.CreateTenantAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new CreateTenantSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new CreateTenantFailedAction(result.ErrorMessage ?? "Failed to create tenant"));
    }

    [EffectMethod]
    public async Task HandleUpdate(UpdateTenantAction action, IDispatcher dispatcher)
    {
        var result = await client.UpdateTenantAsync(action.TenantId, action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new UpdateTenantSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new UpdateTenantFailedAction(result.ErrorMessage ?? "Failed to update tenant"));
    }

    [EffectMethod]
    public async Task HandleDelete(DeleteTenantAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteTenantAsync(action.TenantId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeleteTenantSuccessAction(action.TenantId));
        else
            dispatcher.Dispatch(new DeleteTenantFailedAction(result.ErrorMessage ?? "Failed to delete tenant"));
    }
}
