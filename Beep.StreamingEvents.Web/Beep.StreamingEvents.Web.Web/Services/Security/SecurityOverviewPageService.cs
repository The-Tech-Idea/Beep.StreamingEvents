using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.Web.Services.Security;

public interface ISecurityOverviewPageService
{
    Task<SecurityOverviewSnapshot> LoadSnapshotAsync();
}

public sealed class SecurityOverviewPageService(IStreamingAdminClient adminClient) : ISecurityOverviewPageService
{
    public async Task<SecurityOverviewSnapshot> LoadSnapshotAsync()
    {
        var userStatsTask = LoadUserStatsAsync();
        var apiKeyStatsTask = LoadApiKeyStatsAsync();
        var auditStatsTask = LoadAuditStatsAsync();
        var authStatsTask = LoadAuthStatsAsync();

        await Task.WhenAll(userStatsTask, apiKeyStatsTask, auditStatsTask, authStatsTask).ConfigureAwait(false);

        var userStats = await userStatsTask.ConfigureAwait(false);
        var apiKeyStats = await apiKeyStatsTask.ConfigureAwait(false);
        var auditStats = await auditStatsTask.ConfigureAwait(false);
        var authStats = await authStatsTask.ConfigureAwait(false);

        return new SecurityOverviewSnapshot(
            UserCount: userStats.UserCount,
            RoleCount: userStats.RoleCount,
            ActiveKeyCount: apiKeyStats.ActiveKeyCount,
            TotalKeyCount: apiKeyStats.TotalKeyCount,
            AuditCount: auditStats.AuditCount,
            RecentAuditEntry: auditStats.RecentAuditEntry,
            AuthMode: authStats.AuthMode,
            AuthAuthority: authStats.AuthAuthority,
            AuthLoadFailed: authStats.LoadFailed);
    }

    private async Task<UserStats> LoadUserStatsAsync()
    {
        try
        {
            var usersResult = await adminClient.GetUsersAsync().ConfigureAwait(false);
            if (usersResult.IsSuccess && usersResult.Value is not null)
            {
                return new UserStats(
                    UserCount: usersResult.Value.Count,
                    RoleCount: usersResult.Value
                        .SelectMany(user => user.Roles)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Count());
            }
        }
        catch
        {
        }

        return new UserStats(0, 0);
    }

    private async Task<ApiKeyStats> LoadApiKeyStatsAsync()
    {
        try
        {
            var result = await adminClient.GetApiKeysAsync().ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
            {
                return new ApiKeyStats(
                    ActiveKeyCount: result.Value.Count(key => string.Equals(key.Status, "Active", StringComparison.OrdinalIgnoreCase)),
                    TotalKeyCount: result.Value.Count);
            }
        }
        catch
        {
        }

        return new ApiKeyStats(0, 0);
    }

    private async Task<AuditStats> LoadAuditStatsAsync()
    {
        try
        {
            var totalCountTask = adminClient.GetAuditLogTotalCountAsync(new AuditLogFilter());
            var entriesTask = adminClient.GetAuditLogsAsync(new AuditLogFilter(), 1, 1);

            await Task.WhenAll(totalCountTask, entriesTask).ConfigureAwait(false);

            var totalCountResult = await totalCountTask.ConfigureAwait(false);
            var entriesResult = await entriesTask.ConfigureAwait(false);

            return new AuditStats(
                AuditCount: totalCountResult.IsSuccess ? totalCountResult.Value : 0,
                RecentAuditEntry: entriesResult.IsSuccess && entriesResult.Value is { Count: > 0 }
                    ? entriesResult.Value[0].Timestamp
                    : null);
        }
        catch
        {
            return new AuditStats(0, null);
        }
    }

    private async Task<AuthStats> LoadAuthStatsAsync()
    {
        try
        {
            var result = await adminClient.GetAuthConfigAsync().ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
            {
                return new AuthStats(result.Value.Mode, result.Value.Authority, false);
            }
        }
        catch
        {
        }

        return new AuthStats(AuthMode.Disabled, null, true);
    }

    private sealed record UserStats(int UserCount, int RoleCount);
    private sealed record ApiKeyStats(int ActiveKeyCount, int TotalKeyCount);
    private sealed record AuditStats(int AuditCount, DateTimeOffset? RecentAuditEntry);
    private sealed record AuthStats(string? AuthMode, string? AuthAuthority, bool LoadFailed);
}

public sealed record SecurityOverviewSnapshot(
    int UserCount,
    int RoleCount,
    int ActiveKeyCount,
    int TotalKeyCount,
    int AuditCount,
    DateTimeOffset? RecentAuditEntry,
    string? AuthMode,
    string? AuthAuthority,
    bool AuthLoadFailed);