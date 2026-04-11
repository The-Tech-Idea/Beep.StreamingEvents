using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

/// <summary>
/// Admin service for security configuration — manages auth config, user role assignments,
/// API key lifecycle, and audit log queries.
/// Delegates persistence to <see cref="IAuthConfigStore"/>, <see cref="IUserStore"/>,
/// <see cref="IApiKeyStore"/>, and <see cref="IAuditLogStore"/>.
/// </summary>
public interface IStreamingAdminSecurityService
{
    Task<OperationResult<AuthConfigDto>> GetAuthConfigAsync(CancellationToken ct = default);
    Task<OperationResult<bool>> UpdateAuthConfigAsync(AuthConfigDto config, CancellationToken ct = default);
    Task<OperationResult<bool>> TestAuthConnectionAsync(CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<UserAssignmentDto>>> GetUsersAsync(CancellationToken ct = default);
    Task<OperationResult<bool>> AssignUserRoleAsync(UserAssignmentModel model, CancellationToken ct = default);
    Task<OperationResult<bool>> RevokeUserAccessAsync(string principalId, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<ApiKeyDto>>> GetApiKeysAsync(CancellationToken ct = default);
    Task<OperationResult<GenerateApiKeyResultDto>> GenerateApiKeyAsync(GenerateApiKeyModel model, CancellationToken ct = default);
    Task<OperationResult<bool>> RevokeApiKeyAsync(string keyId, CancellationToken ct = default);
    Task<OperationResult<IReadOnlyList<AuditLogEntryDto>>> GetAuditLogsAsync(AuditLogFilter filter, int page, int pageSize, CancellationToken ct = default);
    Task<OperationResult<int>> GetAuditLogTotalCountAsync(AuditLogFilter filter, CancellationToken ct = default);
}