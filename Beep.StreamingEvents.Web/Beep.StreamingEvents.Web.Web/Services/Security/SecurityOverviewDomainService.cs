using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.Web.Services.Security;

public interface ISecurityOverviewDomainService
{
    SecurityOverviewViewState BuildViewState(SecurityOverviewSnapshot snapshot, bool loadFailed);
}

public sealed class SecurityOverviewDomainService : ISecurityOverviewDomainService
{
    public SecurityOverviewViewState BuildViewState(SecurityOverviewSnapshot snapshot, bool loadFailed)
    {
        if (loadFailed)
        {
            return new SecurityOverviewViewState(
                AuthProvider: "Unknown",
                AuthStatus: "Could not load",
                AuthColor: Color.Error,
                RecentAuditLabel: "Audit status unavailable");
        }

        if (snapshot.AuthLoadFailed)
        {
            return new SecurityOverviewViewState(
                AuthProvider: "Unknown",
                AuthStatus: "Could not load",
                AuthColor: Color.Error,
                RecentAuditLabel: BuildRecentAuditLabel(snapshot.RecentAuditEntry));
        }

        var authProvider = string.IsNullOrWhiteSpace(snapshot.AuthMode) ? "Configured" : snapshot.AuthMode;
        var isDisabled = string.Equals(snapshot.AuthMode, AuthMode.Disabled, StringComparison.OrdinalIgnoreCase);
        var authStatus = isDisabled
            ? "Disabled"
            : string.IsNullOrWhiteSpace(snapshot.AuthAuthority)
                ? "Configured locally"
                : "External authority configured";
        var authColor = isDisabled ? Color.Warning : Color.Success;

        return new SecurityOverviewViewState(
            AuthProvider: authProvider,
            AuthStatus: authStatus,
            AuthColor: authColor,
            RecentAuditLabel: BuildRecentAuditLabel(snapshot.RecentAuditEntry));
    }

    private static string BuildRecentAuditLabel(DateTimeOffset? recentAuditEntry)
        => recentAuditEntry is { } value
            ? $"Last: {value.ToLocalTime():HH:mm:ss}"
            : "No recent entries";
}

public sealed record SecurityOverviewViewState(
    string AuthProvider,
    string AuthStatus,
    Color AuthColor,
    string RecentAuditLabel);