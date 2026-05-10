using Beep.StreamingEvents.Web.Contracts.Admin;

namespace Beep.StreamingEvents.Web.Web.Services.Setup;

public interface ISetupStorageStepPageService
{
    SetupStorageDraft LoadDraft();
    Task<SetupStorageSubmissionResult> SubmitAsync(string provider, string? dbPath);
}

public sealed class SetupStorageStepPageService(
    AdminSetupHttpClient setupClient,
    AdminSetupDraftState setupDraft,
    ISetupStorageStepDomainService domainService) : ISetupStorageStepPageService
{
    public SetupStorageDraft LoadDraft()
        => new(setupDraft.HasStep1, setupDraft.Provider, setupDraft.DbPath);

    public async Task<SetupStorageSubmissionResult> SubmitAsync(string provider, string? dbPath)
    {
        var normalizedPath = domainService.NormalizeDbPath(dbPath);
        setupDraft.SaveStep1(provider, normalizedPath);

        var errors = await setupClient.PostStep1Async(new Step1Request(provider, normalizedPath)).ConfigureAwait(false);

        return errors is null
            ? new SetupStorageSubmissionResult(true, "/admin/setup/step2", [])
            : new SetupStorageSubmissionResult(false, null, errors);
    }
}

public sealed record SetupStorageDraft(bool HasExistingDraft, string Provider, string DbPath);

public sealed record SetupStorageSubmissionResult(bool Succeeded, string? NextRoute, string[] Errors);