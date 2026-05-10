namespace Beep.StreamingEvents.Web.Web.Services.Setup;

public interface ISetupAdminAccountStepDomainService
{
    SetupAdminAccountSummary BuildSummary(string email, string displayName);
    string NormalizeEmail(string email);
    string? NormalizeDisplayName(string? displayName);
}

public sealed class SetupAdminAccountStepDomainService : ISetupAdminAccountStepDomainService
{
    public SetupAdminAccountSummary BuildSummary(string email, string displayName)
    {
        if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(displayName))
        {
            return new SetupAdminAccountSummary(
                Title: "First admin account preview",
                Description: $"{displayName.Trim()} ({email.Trim()}) will become the first secure operator account for this workspace after setup completes.",
                ContinueText: "Continue to authentication");
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            return new SetupAdminAccountSummary(
                Title: "Admin account in progress",
                Description: $"{email.Trim()} will be used to sign in first. Add a recognizable display name so your team can identify this account later.",
                ContinueText: "Continue to authentication");
        }

        return new SetupAdminAccountSummary(
            Title: "What this account does",
            Description: "This user signs in immediately after setup and becomes the first administrator for the workspace.",
            ContinueText: "Continue to authentication");
    }

    public string NormalizeEmail(string email)
        => email.Trim();

    public string? NormalizeDisplayName(string? displayName)
        => string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
}

public sealed record SetupAdminAccountSummary(string Title, string Description, string ContinueText);