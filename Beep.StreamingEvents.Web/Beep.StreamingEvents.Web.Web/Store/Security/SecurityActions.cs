using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.Web.Store.Security;

// ── Auth Config ───────────────────────────────────────────────────────────────
public sealed record LoadAuthConfigAction;
public sealed record LoadAuthConfigSuccessAction(AuthConfigDto Config);
public sealed record LoadAuthConfigFailedAction(string Error);
public sealed record UpdateAuthConfigAction(AuthConfigDto Config);
public sealed record UpdateAuthConfigSuccessAction;
public sealed record UpdateAuthConfigFailedAction(string Error);
public sealed record TestAuthConnectionAction;
public sealed record TestAuthConnectionSuccessAction(bool Connected, string? Error);

// ── Users & Roles ─────────────────────────────────────────────────────────────
public sealed record LoadUsersAction;
public sealed record LoadUsersSuccessAction(IReadOnlyList<UserAssignmentDto> Users);
public sealed record LoadUsersFailedAction(string Error);
public sealed record AssignUserRoleAction(UserAssignmentModel Model);
public sealed record AssignUserRoleSuccessAction;
public sealed record AssignUserRoleFailedAction(string Error);
public sealed record RevokeUserAccessAction(string PrincipalId);
public sealed record RevokeUserAccessSuccessAction(string PrincipalId);
public sealed record RevokeUserAccessFailedAction(string Error);

// ── API Keys ──────────────────────────────────────────────────────────────────
public sealed record LoadApiKeysAction;
public sealed record LoadApiKeysSuccessAction(IReadOnlyList<ApiKeyDto> Keys);
public sealed record LoadApiKeysFailedAction(string Error);
public sealed record GenerateApiKeyAction(GenerateApiKeyModel Model);
public sealed record GenerateApiKeySuccessAction(string KeyId, string PlainKey);
public sealed record GenerateApiKeyFailedAction(string Error);
public sealed record RevokeApiKeyAction(string KeyId);
public sealed record RevokeApiKeySuccessAction(string KeyId);
public sealed record RevokeApiKeyFailedAction(string Error);
public sealed record ClearGeneratedApiKeyAction;

// ── Audit Log ─────────────────────────────────────────────────────────────────
public sealed record LoadAuditLogsAction(AuditLogFilter Filter, int Page = 1, int PageSize = 50);
public sealed record LoadAuditLogsSuccessAction(IReadOnlyList<AuditLogEntryDto> Entries, int TotalCount, int Page);
public sealed record LoadAuditLogsFailedAction(string Error);
