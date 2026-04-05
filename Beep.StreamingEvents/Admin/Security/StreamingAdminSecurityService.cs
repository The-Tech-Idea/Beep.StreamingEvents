using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public sealed class StreamingAdminSecurityService : IStreamingAdminSecurityService
{
    private readonly IAuditLogStore _auditLog;
    private readonly IApiKeyStore _apiKeyStore;
    private readonly IUserStore _userStore;
    private readonly IAuthConfigStore _authConfigStore;
    private readonly ILogger<StreamingAdminService> _logger;

    public StreamingAdminSecurityService(
        IAuditLogStore auditLog,
        IApiKeyStore apiKeyStore,
        IUserStore userStore,
        IAuthConfigStore authConfigStore,
        ILogger<StreamingAdminService> logger)
    {
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(apiKeyStore);
        ArgumentNullException.ThrowIfNull(userStore);
        ArgumentNullException.ThrowIfNull(authConfigStore);
        ArgumentNullException.ThrowIfNull(logger);

        _auditLog = auditLog;
        _apiKeyStore = apiKeyStore;
        _userStore = userStore;
        _authConfigStore = authConfigStore;
        _logger = logger;
    }

    public async Task<OperationResult<AuthConfigDto>> GetAuthConfigAsync(
        CancellationToken ct = default)
    {
        try
        {
            var config = await _authConfigStore.GetAsync(ct).ConfigureAwait(false);
            return OperationResult<AuthConfigDto>.Ok(config);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve auth config");
            return OperationResult<AuthConfigDto>.Fail($"Failed to retrieve auth config: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> UpdateAuthConfigAsync(
        AuthConfigDto config,
        CancellationToken ct = default)
    {
        try
        {
            await _authConfigStore.UpdateAsync(config, ct).ConfigureAwait(false);
            await _auditLog.AppendAsync(new AuditLogEntryDto
            {
                EntryId   = Guid.NewGuid().ToString(),
                Timestamp = DateTimeOffset.UtcNow,
                Principal = "system",
                Action    = "UpdateAuthConfig",
                Resource  = config.Mode
            }, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update auth config");
            return OperationResult<bool>.Fail($"Failed to update auth config: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> TestAuthConnectionAsync(
        CancellationToken ct = default)
    {
        try
        {
            var config = await _authConfigStore.GetAsync(ct).ConfigureAwait(false);
            var ok = config.Mode.Equals(AuthMode.Disabled, StringComparison.OrdinalIgnoreCase)
                  || !string.IsNullOrWhiteSpace(config.Authority);

            return OperationResult<bool>.Ok(ok);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to test auth connection");
            return OperationResult<bool>.Fail($"Auth connection test failed: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<IReadOnlyList<UserAssignmentDto>>> GetUsersAsync(
        CancellationToken ct = default)
    {
        try
        {
            var users = await _userStore.ListAsync(ct).ConfigureAwait(false);
            return OperationResult<IReadOnlyList<UserAssignmentDto>>.Ok(users);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list users");
            return OperationResult<IReadOnlyList<UserAssignmentDto>>.Fail(
                $"Failed to retrieve users: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> AssignUserRoleAsync(
        UserAssignmentModel model,
        CancellationToken ct = default)
    {
        try
        {
            var dto = new UserAssignmentDto
            {
                PrincipalId = model.PrincipalId,
                Email = model.Email,
                Roles = model.Roles,
                TenantScope = model.TenantScope,
                LastLoginAt = null,
            };

            await _userStore.UpsertAsync(dto, ct).ConfigureAwait(false);
            await _auditLog.AppendAsync(new AuditLogEntryDto
            {
                EntryId   = Guid.NewGuid().ToString(),
                Timestamp = DateTimeOffset.UtcNow,
                Principal = model.PrincipalId,
                Action    = "AssignUserRole",
                Resource  = string.Join(",", model.Roles)
            }, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to assign role for {PrincipalId}", model.PrincipalId);
            return OperationResult<bool>.Fail($"Failed to assign user role: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> RevokeUserAccessAsync(
        string principalId,
        CancellationToken ct = default)
    {
        try
        {
            var removed = await _userStore.RemoveAsync(principalId, ct).ConfigureAwait(false);
            if (removed)
                await _auditLog.AppendAsync(new AuditLogEntryDto
                {
                    EntryId   = Guid.NewGuid().ToString(),
                    Timestamp = DateTimeOffset.UtcNow,
                    Principal = principalId,
                    Action    = "RevokeUserAccess",
                    Resource  = principalId
                }, ct).ConfigureAwait(false);
            return removed
                ? OperationResult<bool>.Ok(true)
                : OperationResult<bool>.NotFound($"User '{principalId}' not found");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to revoke access for {PrincipalId}", principalId);
            return OperationResult<bool>.Fail($"Failed to revoke user access: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<IReadOnlyList<ApiKeyDto>>> GetApiKeysAsync(
        CancellationToken ct = default)
    {
        try
        {
            var keys = await _apiKeyStore.ListAsync(ct).ConfigureAwait(false);
            return OperationResult<IReadOnlyList<ApiKeyDto>>.Ok(keys);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list API keys");
            return OperationResult<IReadOnlyList<ApiKeyDto>>.Fail(
                $"Failed to retrieve API keys: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<GenerateApiKeyResultDto>> GenerateApiKeyAsync(
        GenerateApiKeyModel model,
        CancellationToken ct = default)
    {
        try
        {
            var result = await _apiKeyStore.CreateAsync(model, ct).ConfigureAwait(false);
            await _auditLog.AppendAsync(new AuditLogEntryDto
            {
                EntryId   = Guid.NewGuid().ToString(),
                Timestamp = DateTimeOffset.UtcNow,
                Principal = "system",
                Action    = "GenerateApiKey",
                Resource  = model.Description
            }, ct).ConfigureAwait(false);
            return OperationResult<GenerateApiKeyResultDto>.Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to generate API key");
            return OperationResult<GenerateApiKeyResultDto>.Fail(
                $"Failed to generate API key: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> RevokeApiKeyAsync(
        string keyId,
        CancellationToken ct = default)
    {
        try
        {
            await _apiKeyStore.RevokeAsync(keyId, ct).ConfigureAwait(false);
            await _auditLog.AppendAsync(new AuditLogEntryDto
            {
                EntryId   = Guid.NewGuid().ToString(),
                Timestamp = DateTimeOffset.UtcNow,
                Principal = "system",
                Action    = "RevokeApiKey",
                Resource  = keyId
            }, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to revoke API key {KeyId}", keyId);
            return OperationResult<bool>.Fail($"Failed to revoke API key: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<IReadOnlyList<AuditLogEntryDto>>> GetAuditLogsAsync(
        AuditLogFilter filter,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        try
        {
            var (items, _) = await _auditLog
                .QueryAsync(filter, page, pageSize, ct)
                .ConfigureAwait(false);

            return OperationResult<IReadOnlyList<AuditLogEntryDto>>.Ok(items);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to query audit logs");
            return OperationResult<IReadOnlyList<AuditLogEntryDto>>.Fail(
                $"Failed to retrieve audit logs: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<int>> GetAuditLogTotalCountAsync(
        AuditLogFilter filter,
        CancellationToken ct = default)
    {
        try
        {
            var count = await _auditLog.CountAsync(filter, ct).ConfigureAwait(false);
            return OperationResult<int>.Ok(count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to count audit logs");
            return OperationResult<int>.Fail($"Failed to count audit logs: {ex.Message}", 500);
        }
    }
}