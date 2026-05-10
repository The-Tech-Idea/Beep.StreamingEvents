using Beep.StreamingEvents.Web.Web.Infrastructure.Auth;
using Beep.StreamingEvents.Web.Web.Services.UX;

namespace Beep.StreamingEvents.Web.Web.Services.Auth;

public interface IAdminAccessPageService
{
    bool IsAuthenticated { get; }
    Task<string?> EnsureLoginEntryAsync();
    Task<AdminAccessLoginResult> LoginAsync(string email, string password);
    Task LogoutAsync();
}

public sealed class AdminAccessPageService(
    AdminAuthService authService,
    IUIModeService modeService,
    IAdminAccessWorkflowDomainService workflowDomainService) : IAdminAccessPageService
{
    public bool IsAuthenticated => authService.IsAuthenticated;

    public async Task<string?> EnsureLoginEntryAsync()
    {
        await authService.EnsureSetupAsync().ConfigureAwait(false);

        return authService.IsAuthenticated
            ? workflowDomainService.GetHomeRoute(modeService.CurrentMode)
            : null;
    }

    public async Task<AdminAccessLoginResult> LoginAsync(string email, string password)
    {
        var succeeded = await authService.LoginAsync(email, password).ConfigureAwait(false);

        return succeeded
            ? new AdminAccessLoginResult(true, workflowDomainService.GetHomeRoute(modeService.CurrentMode), null)
            : new AdminAccessLoginResult(false, null, workflowDomainService.GetInvalidCredentialsMessage());
    }

    public Task LogoutAsync()
        => authService.LogoutAsync();
}

public sealed record AdminAccessLoginResult(bool Succeeded, string? RedirectRoute, string? ErrorMessage);