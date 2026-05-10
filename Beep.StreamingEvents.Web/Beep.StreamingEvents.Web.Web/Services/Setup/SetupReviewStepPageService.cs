using Beep.StreamingEvents.Web.Contracts.Admin;

namespace Beep.StreamingEvents.Web.Web.Services.Setup;

public interface ISetupReviewStepPageService
{
    Task<SetupSummaryResponse?> LoadSummaryAsync();
    Task<SetupReviewFinalizeResult> FinalizeAsync();
}

public sealed class SetupReviewStepPageService(
    AdminSetupHttpClient setupClient,
    AdminSetupDraftState setupDraft) : ISetupReviewStepPageService
{
    public async Task<SetupSummaryResponse?> LoadSummaryAsync()
    {
        var summary = await setupClient.GetSummaryAsync().ConfigureAwait(false);
        return summary ?? BuildDraftSummary();
    }

    public async Task<SetupReviewFinalizeResult> FinalizeAsync()
    {
        var errors = await setupClient.FinalizeAsync().ConfigureAwait(false);
        return errors is null
            ? new SetupReviewFinalizeResult(true, "/admin/login", [])
            : new SetupReviewFinalizeResult(false, null, errors);
    }

    private SetupSummaryResponse? BuildDraftSummary()
    {
        if (!setupDraft.HasAnyDraft)
        {
            return null;
        }

        return new SetupSummaryResponse(
            IsComplete: false,
            DbProvider: setupDraft.Provider,
            DbPath: string.IsNullOrWhiteSpace(setupDraft.DbPath) ? null : setupDraft.DbPath,
            AuthMode: setupDraft.AuthMode,
            AdminEmail: setupDraft.AdminEmail);
    }
}

public sealed record SetupReviewFinalizeResult(bool Succeeded, string? NextRoute, string[] Errors);