using Beep.StreamingEvents.Web.Contracts.Admin;

namespace Beep.StreamingEvents.Web.Web.Services.Setup;

public interface ISetupAuthModeStepPageService
{
    SetupAuthModeDraft LoadDraft();
    Task<SetupAuthModeSubmissionResult> SubmitAsync(string authMode, string? jwtSecret, string? oidcAuthority, string? oidcClientId);
}

public sealed class SetupAuthModeStepPageService(
    AdminSetupHttpClient setupClient,
    AdminSetupDraftState setupDraft,
    ISetupAuthModeStepDomainService domainService) : ISetupAuthModeStepPageService
{
    public SetupAuthModeDraft LoadDraft()
        => new(setupDraft.HasStep3, setupDraft.AuthMode, setupDraft.JwtSecret, setupDraft.OidcAuthority, setupDraft.OidcClientId);

    public async Task<SetupAuthModeSubmissionResult> SubmitAsync(string authMode, string? jwtSecret, string? oidcAuthority, string? oidcClientId)
    {
        var normalizedJwtSecret = domainService.NormalizeOptionalValue(jwtSecret);
        var normalizedAuthority = domainService.NormalizeOptionalValue(oidcAuthority);
        var normalizedClientId = domainService.NormalizeOptionalValue(oidcClientId);

        var validationErrors = domainService.ValidateSelection(authMode, normalizedJwtSecret, normalizedAuthority, normalizedClientId);
        if (validationErrors.Length > 0)
        {
            return new SetupAuthModeSubmissionResult(false, null, validationErrors);
        }

        setupDraft.SaveStep3(authMode, normalizedJwtSecret, normalizedAuthority, normalizedClientId);

        var errors = await setupClient.PostStep3Async(new Step3Request(authMode, normalizedJwtSecret, normalizedAuthority, normalizedClientId)).ConfigureAwait(false);

        return errors is null
            ? new SetupAuthModeSubmissionResult(true, "/admin/setup/step4", [])
            : new SetupAuthModeSubmissionResult(false, null, errors);
    }
}

public sealed record SetupAuthModeDraft(bool HasExistingDraft, string AuthMode, string JwtSecret, string OidcAuthority, string OidcClientId);

public sealed record SetupAuthModeSubmissionResult(bool Succeeded, string? NextRoute, string[] Errors);