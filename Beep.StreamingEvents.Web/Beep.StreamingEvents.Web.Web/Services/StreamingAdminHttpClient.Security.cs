using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<AuthConfigDto>> GetAuthConfigAsync(CancellationToken ct = default)
        => GetAsync<AuthConfigDto>("/api/v1/security/auth-config", ct);

    public Task<OperationResult<bool>> UpdateAuthConfigAsync(AuthConfigDto config, CancellationToken ct = default)
        => PutAsync<AuthConfigDto, bool>("/api/v1/security/auth-config", config, ct);

    public Task<OperationResult<bool>> TestAuthConnectionAsync(CancellationToken ct = default)
        => PostAsync<object, bool>("/api/v1/security/auth/test", new { }, ct);

    public Task<OperationResult<IReadOnlyList<UserAssignmentDto>>> GetUsersAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<UserAssignmentDto>>("/api/v1/security/users", ct);

    public Task<OperationResult<bool>> AssignUserRoleAsync(UserAssignmentModel model, CancellationToken ct = default)
        => PostAsync<UserAssignmentModel, bool>("/api/v1/security/users", model, ct);

    public Task<OperationResult<bool>> RevokeUserAccessAsync(string principalId, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/security/users/{Uri.EscapeDataString(principalId)}", ct);

    public Task<OperationResult<IReadOnlyList<ApiKeyDto>>> GetApiKeysAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<ApiKeyDto>>("/api/v1/security/api-keys", ct);

    public Task<OperationResult<GenerateApiKeyResultDto>> GenerateApiKeyAsync(GenerateApiKeyModel model, CancellationToken ct = default)
        => PostAsync<GenerateApiKeyModel, GenerateApiKeyResultDto>("/api/v1/security/api-keys", model, ct);

    public Task<OperationResult<bool>> RevokeApiKeyAsync(string keyId, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/security/api-keys/{Uri.EscapeDataString(keyId)}", ct);

    public Task<OperationResult<IReadOnlyList<AuditLogEntryDto>>> GetAuditLogsAsync(
        AuditLogFilter filter, int page, int pageSize, CancellationToken ct = default)
    {
        var url = $"/api/v1/security/audit?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(filter.Principal))
            url += $"&principal={Uri.EscapeDataString(filter.Principal)}";
        if (!string.IsNullOrWhiteSpace(filter.Action))
            url += $"&action={Uri.EscapeDataString(filter.Action)}";
        if (!string.IsNullOrWhiteSpace(filter.Result))
            url += $"&result={Uri.EscapeDataString(filter.Result)}";
        return GetAsync<IReadOnlyList<AuditLogEntryDto>>(url, ct);
    }

    public Task<OperationResult<int>> GetAuditLogTotalCountAsync(CancellationToken ct = default)
        => GetAsync<int>("/api/v1/security/audit/count", ct);
}
