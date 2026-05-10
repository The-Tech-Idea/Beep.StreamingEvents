using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Security;

public sealed class SecurityEffects(IStreamingAdminClient client)
{
    // ── Auth Config ───────────────────────────────────────────────────────────

    [EffectMethod(typeof(LoadAuthConfigAction))]
    public async Task HandleLoadAuthConfig(IDispatcher dispatcher)
    {
        var result = await client.GetAuthConfigAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadAuthConfigSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadAuthConfigFailedAction(result.ErrorMessage ?? "Failed to load auth config"));
    }

    [EffectMethod]
    public async Task HandleUpdateAuthConfig(UpdateAuthConfigAction action, IDispatcher dispatcher)
    {
        var result = await client.UpdateAuthConfigAsync(action.Config).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new UpdateAuthConfigSuccessAction());
        else
            dispatcher.Dispatch(new UpdateAuthConfigFailedAction(result.ErrorMessage ?? "Failed to update auth config"));
    }

    [EffectMethod(typeof(TestAuthConnectionAction))]
    public async Task HandleTestAuthConnection(IDispatcher dispatcher)
    {
        var result = await client.TestAuthConnectionAsync().ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new TestAuthConnectionSuccessAction(result.Value, null));
        else
            dispatcher.Dispatch(new TestAuthConnectionSuccessAction(false, result.ErrorMessage ?? "Connection test failed"));
    }

    // ── Users & Roles ─────────────────────────────────────────────────────────

    [EffectMethod(typeof(LoadUsersAction))]
    public async Task HandleLoadUsers(IDispatcher dispatcher)
    {
        var result = await client.GetUsersAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadUsersSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadUsersFailedAction(result.ErrorMessage ?? "Failed to load users"));
    }

    [EffectMethod]
    public async Task HandleAssignUserRole(AssignUserRoleAction action, IDispatcher dispatcher)
    {
        var result = await client.AssignUserRoleAsync(action.Model).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new AssignUserRoleSuccessAction());
            dispatcher.Dispatch(new LoadUsersAction());
        }
        else
            dispatcher.Dispatch(new AssignUserRoleFailedAction(result.ErrorMessage ?? "Failed to assign user role"));
    }

    [EffectMethod]
    public async Task HandleRevokeUserAccess(RevokeUserAccessAction action, IDispatcher dispatcher)
    {
        var result = await client.RevokeUserAccessAsync(action.PrincipalId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new RevokeUserAccessSuccessAction(action.PrincipalId));
        else
            dispatcher.Dispatch(new RevokeUserAccessFailedAction(result.ErrorMessage ?? "Failed to revoke user access"));
    }

    // ── API Keys ──────────────────────────────────────────────────────────────

    [EffectMethod(typeof(LoadApiKeysAction))]
    public async Task HandleLoadApiKeys(IDispatcher dispatcher)
    {
        var result = await client.GetApiKeysAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadApiKeysSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadApiKeysFailedAction(result.ErrorMessage ?? "Failed to load API keys"));
    }

    [EffectMethod]
    public async Task HandleGenerateApiKey(GenerateApiKeyAction action, IDispatcher dispatcher)
    {
        var result = await client.GenerateApiKeyAsync(action.Model).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new GenerateApiKeySuccessAction(result.Value.KeyId, result.Value.PlainKey));
        else
            dispatcher.Dispatch(new GenerateApiKeyFailedAction(result.ErrorMessage ?? "Failed to generate API key"));
    }

    [EffectMethod]
    public async Task HandleRevokeApiKey(RevokeApiKeyAction action, IDispatcher dispatcher)
    {
        var result = await client.RevokeApiKeyAsync(action.KeyId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new RevokeApiKeySuccessAction(action.KeyId));
        else
            dispatcher.Dispatch(new RevokeApiKeyFailedAction(result.ErrorMessage ?? "Failed to revoke API key"));
    }

    // ── Audit Log ─────────────────────────────────────────────────────────────

    [EffectMethod]
    public async Task HandleLoadAuditLogs(LoadAuditLogsAction action, IDispatcher dispatcher)
    {
        var result = await client.GetAuditLogsAsync(action.Filter, action.Page, action.PageSize).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
        {
            var count = await client.GetAuditLogTotalCountAsync(action.Filter).ConfigureAwait(false);
            var totalCount = count.IsSuccess ? count.Value : result.Value.Count;
            dispatcher.Dispatch(new LoadAuditLogsSuccessAction(result.Value, totalCount, action.Page));
        }
        else
            dispatcher.Dispatch(new LoadAuditLogsFailedAction(result.ErrorMessage ?? "Failed to load audit logs"));
    }
}
