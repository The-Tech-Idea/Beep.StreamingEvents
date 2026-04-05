using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public async Task<OperationResult<AuthConfigDto>> GetAuthConfigAsync(
        CancellationToken ct = default)
        => await _securityService.GetAuthConfigAsync(ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> UpdateAuthConfigAsync(
        AuthConfigDto config, CancellationToken ct = default)
        => await _securityService.UpdateAuthConfigAsync(config, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> TestAuthConnectionAsync(
        CancellationToken ct = default)
        => await _securityService.TestAuthConnectionAsync(ct).ConfigureAwait(false);

    public async Task<OperationResult<IReadOnlyList<UserAssignmentDto>>> GetUsersAsync(
        CancellationToken ct = default)
        => await _securityService.GetUsersAsync(ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> AssignUserRoleAsync(
        UserAssignmentModel model, CancellationToken ct = default)
        => await _securityService.AssignUserRoleAsync(model, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> RevokeUserAccessAsync(
        string principalId, CancellationToken ct = default)
        => await _securityService.RevokeUserAccessAsync(principalId, ct).ConfigureAwait(false);

    public async Task<OperationResult<IReadOnlyList<ApiKeyDto>>> GetApiKeysAsync(
        CancellationToken ct = default)
        => await _securityService.GetApiKeysAsync(ct).ConfigureAwait(false);

    public async Task<OperationResult<GenerateApiKeyResultDto>> GenerateApiKeyAsync(
        GenerateApiKeyModel model, CancellationToken ct = default)
        => await _securityService.GenerateApiKeyAsync(model, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> RevokeApiKeyAsync(
        string keyId, CancellationToken ct = default)
        => await _securityService.RevokeApiKeyAsync(keyId, ct).ConfigureAwait(false);

    public async Task<OperationResult<IReadOnlyList<AuditLogEntryDto>>> GetAuditLogsAsync(
        AuditLogFilter filter, int page, int pageSize, CancellationToken ct = default)
        => await _securityService.GetAuditLogsAsync(filter, page, pageSize, ct).ConfigureAwait(false);

    public async Task<OperationResult<int>> GetAuditLogTotalCountAsync(
        AuditLogFilter filter, CancellationToken ct = default)
        => await _securityService.GetAuditLogTotalCountAsync(filter, ct).ConfigureAwait(false);
}
