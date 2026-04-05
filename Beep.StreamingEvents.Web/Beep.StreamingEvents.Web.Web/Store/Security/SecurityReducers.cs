using Fluxor;
using System.Collections.Immutable;

namespace Beep.StreamingEvents.Web.Web.Store.Security;

public static class SecurityReducers
{
    // Loading flag
    [ReducerMethod(typeof(LoadAuthConfigAction))]
    public static SecurityState OnLoadAuthConfig(SecurityState s) =>
        s with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static SecurityState OnLoadAuthConfigSuccess(SecurityState s, LoadAuthConfigSuccessAction a) =>
        s with { IsLoading = false, AuthConfig = a.Config };

    [ReducerMethod]
    public static SecurityState OnLoadAuthConfigFailed(SecurityState s, LoadAuthConfigFailedAction a) =>
        s with { IsLoading = false, Error = a.Error };

    [ReducerMethod(typeof(UpdateAuthConfigAction))]
    public static SecurityState OnUpdateAuthConfig(SecurityState s) =>
        s with { IsLoading = true, Error = null };

    [ReducerMethod(typeof(UpdateAuthConfigSuccessAction))]
    public static SecurityState OnUpdateAuthConfigSuccess(SecurityState s) =>
        s with { IsLoading = false };

    [ReducerMethod]
    public static SecurityState OnUpdateAuthConfigFailed(SecurityState s, UpdateAuthConfigFailedAction a) =>
        s with { IsLoading = false, Error = a.Error };

    [ReducerMethod(typeof(TestAuthConnectionAction))]
    public static SecurityState OnTestAuth(SecurityState s) =>
        s with { IsLoading = true, AuthTestResult = null, AuthTestError = null };

    [ReducerMethod]
    public static SecurityState OnTestAuthSuccess(SecurityState s, TestAuthConnectionSuccessAction a) =>
        s with { IsLoading = false, AuthTestResult = a.Connected, AuthTestError = a.Error };

    // Users
    [ReducerMethod(typeof(LoadUsersAction))]
    public static SecurityState OnLoadUsers(SecurityState s) =>
        s with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static SecurityState OnLoadUsersSuccess(SecurityState s, LoadUsersSuccessAction a) =>
        s with { IsLoading = false, Users = a.Users.ToImmutableList() };

    [ReducerMethod]
    public static SecurityState OnLoadUsersFailed(SecurityState s, LoadUsersFailedAction a) =>
        s with { IsLoading = false, Error = a.Error };

    [ReducerMethod]
    public static SecurityState OnRevokeUserSuccess(SecurityState s, RevokeUserAccessSuccessAction a) =>
        s with { Users = s.Users.RemoveAll(u => u.PrincipalId == a.PrincipalId) };

    // API Keys
    [ReducerMethod(typeof(LoadApiKeysAction))]
    public static SecurityState OnLoadApiKeys(SecurityState s) =>
        s with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static SecurityState OnLoadApiKeysSuccess(SecurityState s, LoadApiKeysSuccessAction a) =>
        s with { IsLoading = false, ApiKeys = a.Keys.ToImmutableList() };

    [ReducerMethod]
    public static SecurityState OnLoadApiKeysFailed(SecurityState s, LoadApiKeysFailedAction a) =>
        s with { IsLoading = false, Error = a.Error };

    [ReducerMethod]
    public static SecurityState OnGenerateApiKeySuccess(SecurityState s, GenerateApiKeySuccessAction a) =>
        s with { GeneratedApiKey = a.PlainKey, GeneratedApiKeyId = a.KeyId };

    [ReducerMethod]
    public static SecurityState OnRevokeApiKeySuccess(SecurityState s, RevokeApiKeySuccessAction a) =>
        s with { ApiKeys = s.ApiKeys.RemoveAll(k => k.KeyId == a.KeyId) };

    [ReducerMethod(typeof(ClearGeneratedApiKeyAction))]
    public static SecurityState OnClearGeneratedKey(SecurityState s) =>
        s with { GeneratedApiKey = null, GeneratedApiKeyId = null };

    // Audit log
    [ReducerMethod(typeof(LoadAuditLogsAction))]
    public static SecurityState OnLoadAuditLogs(SecurityState s) =>
        s with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static SecurityState OnLoadAuditLogsSuccess(SecurityState s, LoadAuditLogsSuccessAction a) =>
        s with { IsLoading = false, AuditLog = a.Entries.ToImmutableList(), AuditLogTotalCount = a.TotalCount, AuditPage = a.Page };

    [ReducerMethod]
    public static SecurityState OnLoadAuditLogsFailed(SecurityState s, LoadAuditLogsFailedAction a) =>
        s with { IsLoading = false, Error = a.Error };
}
