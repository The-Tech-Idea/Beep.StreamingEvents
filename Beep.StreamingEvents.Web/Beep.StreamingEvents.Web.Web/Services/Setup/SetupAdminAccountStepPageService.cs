using Beep.StreamingEvents.Web.Contracts.Admin;

namespace Beep.StreamingEvents.Web.Web.Services.Setup;

public interface ISetupAdminAccountStepPageService
{
    SetupAdminAccountDraft LoadDraft();
    Task<SetupAdminAccountSubmissionResult> SubmitAsync(string email, string? displayName, string password);
}

public sealed class SetupAdminAccountStepPageService(
    AdminSetupHttpClient setupClient,
    AdminSetupDraftState setupDraft,
    ISetupAdminAccountStepDomainService domainService) : ISetupAdminAccountStepPageService
{
    public SetupAdminAccountDraft LoadDraft()
        => new(setupDraft.HasStep2, setupDraft.AdminEmail, setupDraft.AdminDisplayName);

    public async Task<SetupAdminAccountSubmissionResult> SubmitAsync(string email, string? displayName, string password)
    {
        var normalizedEmail = domainService.NormalizeEmail(email);
        var normalizedDisplayName = domainService.NormalizeDisplayName(displayName);
        var requestDisplayName = string.IsNullOrWhiteSpace(normalizedDisplayName)
            ? normalizedEmail
            : normalizedDisplayName;

        setupDraft.SaveStep2(normalizedEmail, requestDisplayName);

        var errors = await setupClient.PostStep2Async(new Step2Request(normalizedEmail, requestDisplayName, password)).ConfigureAwait(false);

        return errors is null
            ? new SetupAdminAccountSubmissionResult(true, "/admin/setup/step3", [])
            : new SetupAdminAccountSubmissionResult(false, null, errors);
    }
}

public sealed record SetupAdminAccountDraft(bool HasExistingDraft, string Email, string DisplayName);

public sealed record SetupAdminAccountSubmissionResult(bool Succeeded, string? NextRoute, string[] Errors);