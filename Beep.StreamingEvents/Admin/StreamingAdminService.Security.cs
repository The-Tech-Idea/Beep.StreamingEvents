using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public Task<OperationResult<AuthConfigDto>> GetAuthConfigAsync(
        CancellationToken ct = default)
        => _securityService.GetAuthConfigAsync(ct);

    public Task<OperationResult<bool>> UpdateAuthConfigAsync(
        AuthConfigDto config, CancellationToken ct = default)
        => _securityService.UpdateAuthConfigAsync(config, ct);

    public Task<OperationResult<bool>> TestAuthConnectionAsync(
        CancellationToken ct = default)
        => _securityService.TestAuthConnectionAsync(ct);

    public Task<OperationResult<IReadOnlyList<UserAssignmentDto>>> GetUsersAsync(
        CancellationToken ct = default)
        => _securityService.GetUsersAsync(ct);

    public Task<OperationResult<bool>> AssignUserRoleAsync(
        UserAssignmentModel model, CancellationToken ct = default)
        => _securityService.AssignUserRoleAsync(model, ct);

    public Task<OperationResult<bool>> RevokeUserAccessAsync(
        string principalId, CancellationToken ct = default)
        => _securityService.RevokeUserAccessAsync(principalId, ct);

    public Task<OperationResult<IReadOnlyList<ApiKeyDto>>> GetApiKeysAsync(
        CancellationToken ct = default)
        => _securityService.GetApiKeysAsync(ct);

    public Task<OperationResult<GenerateApiKeyResultDto>> GenerateApiKeyAsync(
        GenerateApiKeyModel model, CancellationToken ct = default)
        => _securityService.GenerateApiKeyAsync(model, ct);

    public Task<OperationResult<bool>> RevokeApiKeyAsync(
        string keyId, CancellationToken ct = default)
        => _securityService.RevokeApiKeyAsync(keyId, ct);

    public Task<OperationResult<IReadOnlyList<AuditLogEntryDto>>> GetAuditLogsAsync(
        AuditLogFilter filter, int page, int pageSize, CancellationToken ct = default)
        => _securityService.GetAuditLogsAsync(filter, page, pageSize, ct);

    public Task<OperationResult<int>> GetAuditLogTotalCountAsync(
        AuditLogFilter filter, CancellationToken ct = default)
        => _securityService.GetAuditLogTotalCountAsync(filter, ct);
}
