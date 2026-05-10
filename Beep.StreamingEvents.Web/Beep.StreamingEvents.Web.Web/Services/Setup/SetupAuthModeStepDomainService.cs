namespace Beep.StreamingEvents.Web.Web.Services.Setup;

public interface ISetupAuthModeStepDomainService
{
    SetupAuthModeSummary BuildSummary(string authMode);
    string GetAuthOptionClass(string currentAuthMode, string authMode);
    string[] ValidateSelection(string authMode, string? jwtSecret, string? oidcAuthority, string? oidcClientId);
    string? NormalizeOptionalValue(string? value);
}

public sealed class SetupAuthModeStepDomainService : ISetupAuthModeStepDomainService
{
    public SetupAuthModeSummary BuildSummary(string authMode)
        => authMode switch
        {
            "oidc" => new SetupAuthModeSummary(
                Title: "External identity mode selected",
                Description: "OpenID Connect fits environments where your identity provider is already provisioned and ready for this admin UI.",
                ContinueText: "Continue to review"),
            "apikey" => new SetupAuthModeSummary(
                Title: "Automation-first mode selected",
                Description: "API key only is best when this environment is automation-driven and does not need interactive admin sign-in yet.",
                ContinueText: "Continue to review"),
            _ => new SetupAuthModeSummary(
                Title: "Recommended starting point",
                Description: "Local login is the fastest beginner-friendly default unless you already know this environment must integrate with an external identity provider.",
                ContinueText: "Continue to review")
        };

    public string GetAuthOptionClass(string currentAuthMode, string authMode)
    {
        var suffix = string.Equals(currentAuthMode, authMode, StringComparison.OrdinalIgnoreCase) ? " is-active" : string.Empty;
        return $"beep-beginner-mode-option{suffix}";
    }

    public string[] ValidateSelection(string authMode, string? jwtSecret, string? oidcAuthority, string? oidcClientId)
    {
        if (string.Equals(authMode, "local", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(jwtSecret))
        {
            return ["JWT signing secret is required when local authentication is selected."];
        }

        if (string.Equals(authMode, "oidc", StringComparison.OrdinalIgnoreCase))
        {
            var issues = new List<string>();

            if (string.IsNullOrWhiteSpace(oidcAuthority))
            {
                issues.Add("OIDC authority URL is required when OpenID Connect is selected.");
            }

            if (string.IsNullOrWhiteSpace(oidcClientId))
            {
                issues.Add("OIDC client id is required when OpenID Connect is selected.");
            }

            return issues.ToArray();
        }

        return [];
    }

    public string? NormalizeOptionalValue(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record SetupAuthModeSummary(string Title, string Description, string ContinueText);