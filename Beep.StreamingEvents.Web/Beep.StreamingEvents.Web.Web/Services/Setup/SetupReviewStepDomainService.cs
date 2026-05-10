using Beep.StreamingEvents.Web.Contracts.Admin;

namespace Beep.StreamingEvents.Web.Web.Services.Setup;

public interface ISetupReviewStepDomainService
{
    string GetDbPathLabel(SetupSummaryResponse? summary);
    string GetAdminEmailLabel(SetupSummaryResponse? summary);
    string GetAuthModeLabel(SetupSummaryResponse? summary);
    string GetAuthModeDescription(SetupSummaryResponse? summary);
}

public sealed class SetupReviewStepDomainService : ISetupReviewStepDomainService
{
    public string GetDbPathLabel(SetupSummaryResponse? summary)
        => string.IsNullOrWhiteSpace(summary?.DbPath)
            ? "Using the default database path for this deployment"
            : summary.DbPath;

    public string GetAdminEmailLabel(SetupSummaryResponse? summary)
        => string.IsNullOrWhiteSpace(summary?.AdminEmail)
            ? "Admin email will be created from the previous step"
            : summary.AdminEmail;

    public string GetAuthModeLabel(SetupSummaryResponse? summary)
        => summary?.AuthMode?.ToLowerInvariant() switch
        {
            "local" => "Local login",
            "oidc" => "OpenID Connect",
            "apikey" => "API key only",
            _ => summary?.AuthMode ?? "Authentication not selected"
        };

    public string GetAuthModeDescription(SetupSummaryResponse? summary)
        => summary?.AuthMode?.ToLowerInvariant() switch
        {
            "local" => "Admins will sign in directly through Beep Streaming using the configured local credentials and JWT tokens.",
            "oidc" => "Admins will authenticate through your external OpenID Connect provider before entering the workspace.",
            "apikey" => "Administrative access is configured for automation-oriented flows without interactive login as the primary path.",
            _ => "Authentication settings will be applied from the previous step."
        };
}